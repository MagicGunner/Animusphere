function audit(upstream,folder,manifest)
% Independent CUFSM matrix assembly from nominal geometry and signed loads.
addpath(genpath(upstream));
cases=readlines(manifest); cases=cases(2:end); cases=cases(strlength(cases)>0);
rows=table;
paired=isfile(fullfile(folder,'paired-member.txt'));
for line=cases'
 c=split(line,','); id=join(c,'-'); d=str2double(c(2)); L=str2double(c(4));
 m=double(char(c(5)))-double('0'); bc=char(c(3)); bc=[bc(1) '-' bc(2)];
 obs=jsondecode(fileread(fullfile(folder,'actual',id+".json")));
 [xy,ij,t]=geometry(c(1),d);
 n=size(xy,1); order=4*n*numel(m); assert(order==obs.size.FullOrder);
 status=string(obs.status); matrixError=NaN; rootError=NaN; minMAC=NaN; angle=NaN;
 residual=NaN; first=NaN; count=0; fieldError=NaN; assessment="OverBudget";
 if order>240
    assert(status=="Failed" && isempty(obs.K) && isempty(obs.modes));
 else
    [K,G,F,loads]=pencil(xy,ij,t,L,bc,m,c(6));
    assert(norm([[obs.Nodes.XMm]' [obs.Nodes.ZMm]']-xy,inf)<1e-10 && strcmp(obs.storage,'ColumnMajor'));
    assert(isequal([obs.Strips.StartNodeId;obs.Strips.EndNodeId]',ij));
    free=true(order,1);
    if c(1)=="restrained"
       for slot=0:numel(m)-1,free(4*n*slot+[1 2*n+1])=false;end
       K=K(free,free); G=G(free,free); F=F(free,free);
    end
    assert(sum(free)==obs.size.ReducedOrder);
    matrixError=max([difference(obs.K,K),difference(obs.G,G)]);
    if any(F(:)),matrixError=max(matrixError,difference(obs.F,F));end
    assert(matrixError<=1e-12,id+" matrix");
    if paired
        for key=["K","G","F"]
            buffer=obs.(key);
            if ~isempty(buffer)
                matrix=reshape(buffer,sum(free),sum(free)); assert(isequal(matrix,matrix'),id+" reciprocity");
            end
        end
    end
    E=K-F; [R,flag]=chol((E+E')/2);
    if flag~=0
       assert(isempty(obs.modes) && any(status==["InitialUnstable","InitialIndeterminate"]));
       assessment="PreloadRefused";
    else
       S=R'\((G+G')/2)/R; [U,mu]=eig((S+S')/2,'vector');
       [mu,k]=sort(mu,'descend'); lambda=1./mu(mu>0); V=R\U(:,k(mu>0));
       if ~isempty(lambda),first=lambda(1);end
       if status=="NoPositiveRoot",assert(isempty(lambda));end
       if status=="CertifiedModes"
          count=numel(obs.modes); expected=3;
          while expected<numel(lambda) && abs(lambda(expected+1)-lambda(expected))<=1e-6*lambda(expected+1)
              expected=expected+1;
          end
          assert(count==expected,id+" incomplete prefix");
          fullVectors=[obs.modes.RawEigenvector];
          assert(all(fullVectors(~free,:)==0,'all'));
          actual=fullVectors(free,:); rootError=0; residual=0; fieldError=0;
          for j=1:count
            v=actual(:,j); l=obs.modes(j).LoadFactorLambda;
            rootError=max(rootError,abs(l/lambda(j)-1));
            residual=max(residual,norm(E*v-l*G*v)/((norm(E,'fro')+abs(l)*norm(G,'fro'))*norm(v)));
            group=find(abs(lambda-lambda(j))<=1e-6*lambda(j));
            if isscalar(group)
                mac=abs(v'*V(:,j))^2/(norm(v)*norm(V(:,j)))^2;
                minMAC=min([minMAC mac],[],'omitnan');
            else
                angle=max([angle subspace(actual(:,group),V(:,group))],[],'omitnan');
                assert(numel(unique([obs.modes(group).ClusterId]))==1);
            end
            assert(abs(obs.modes(j).CriticalAxialForceN-(loads(1)+loads(2)*l))<1e-7*max(1,abs(loads(1))+abs(loads(2)*l)));
            assert(abs(obs.modes(j).CriticalMomentXMxNmm-loads(3)*l)<1e-7*max(1,abs(loads(3)*l)));
            if loads(4)~=0, assert(abs(obs.modes(j).CriticalMomentZMzNmm-loads(4)*l)<1e-7*abs(loads(4)*l));end
            dispXYZ=zeros(3,1); xi=.37;
            for slot=1:numel(m)
                h=m(slot); a=4*n*(slot-1); Y=Ym_at_ys(bc,h,xi*L,L);
                % Complex step differentiates the upstream analytic shape without subtraction.
                gv=imag(Ym_at_ys(bc,h,(xi+1i*1e-20)*L,L))/(h*pi*1e-20);
                dispXYZ=dispXYZ+[fullVectors(a+1,j)*Y;fullVectors(a+2,j)*gv;fullVectors(a+2*n+1,j)*Y];
            end
            if isfield(obs.modes(j),'stripSamples')
                err=stripFields(bc,L,m,xy,ij,fullVectors(:,j),obs.modes(j).stripSamples);
                fieldError=max(fieldError,err);
            end
            sample=obs.modes(j).sample;
            fieldError=max(fieldError,norm(dispXYZ-[sample.X;sample.Y;sample.Z]));
          end
          assert(rootError<=.001 && residual<=1e-8 && fieldError<=1e-10 && ...
             (isnan(minMAC)||minMAC>=.999) && (isnan(angle)||angle<=1e-6),id+" spectrum or reconstruction");
          assessment="Matched";
       else
          assert(isempty(obs.modes));
          switch status
          case "NoPositiveRoot", assessment="NoPositiveRoot";
          case "Cancelled", assessment="Cancelled";
          case {"Uncertified","InitialIndeterminate"}, assessment="CertificateRefused";
          otherwise, error('Unexpected status %s for %s',status,id);
          end
       end
    end
 end
 elapsedMs=obs.elapsedMs; bytes=obs.size.PencilBytes;
 rows=[rows;table(id,order,bytes,status,assessment,first,count,matrixError,rootError,residual,minMAC,angle,fieldError,elapsedMs)]; %#ok<AGROW>
end
writetable(rows,fullfile(folder,'comparison.csv'));
if endsWith(manifest,'supplement.csv'),return;end
% Independent refinements vary one discretization at a time. Orders above the
% worker limit run only in the upstream reference environment.
conv=table;
for shape=["open","closed"]
 for bc=["S-S","C-C","S-C"]
  for L=[600 1800]
   axes=["section","longitudinal"];
   if shape=="closed", axes=[axes "corner"];end
   for axis=axes
    if axis=="longitudinal", levels=[1 2 3 4 6 8]; else, levels=[2 3 4 6];end
    previous=NaN;
    for level=levels
      d=3; terms=3; cornerDivisions=2;
      switch axis
      case "section",d=level;
      case "corner",cornerDivisions=level;
      case "longitudinal",terms=level;
      end
      clock=tic;
      [xy,ij,t]=geometry(shape,d,cornerDivisions);
      [K,G]=pencil(xy,ij,t,L,char(bc),1:terms,"axial");
      R=chol((K+K')/2); S=R'\((G+G')/2)/R;
      first=1/max(eig((S+S')/2)); order=size(K,1);
      relativeChange=abs(first/previous-1); previous=first;
      referenceMs=1000*toc(clock); pencilBytes=16*order^2;
      conv=[conv;table(shape,bc,L,axis,d,cornerDivisions,terms,order,first,relativeChange,referenceMs,pencilBytes)]; %#ok<AGROW>
    end
   end
  end
 end
end
writetable(conv,fullfile(folder,'refinement.csv'));
end

function err=stripFields(bc,L,m,xy,ij,v,samples)
% CUFSM dispshp2.m interpolation at strip midwidth, including the two rotations.
 n=size(xy,1); err=0; stations=[0 .37 1];
 for k=1:size(ij,1)
    ends=ij(k,:); delta=xy(ends(2),:)-xy(ends(1),:); b=norm(delta);
    T=[delta(1) delta(2);-delta(2) delta(1)]/b;
    expected=zeros(3,3);
    for h=1:numel(m)
       a=4*n*(h-1); uv=2*ends-1; wr=2*n+uv;
       local=T*[reshape(v(a+uv),1,2);reshape(v(a+wr),1,2)];
       normal=mean(local(2,:))+b*(v(a+wr(1)+1)-v(a+wr(2)+1))/8;
       xz=T'*[mean(local(1,:));normal];
       Y=Ym_at_ys(bc,m(h),stations*L,L);
       G=imag(Ym_at_ys(bc,m(h),(stations+1i*1e-20)*L,L))/(m(h)*pi*1e-20);
       expected=expected+[xz(1)*Y;mean(v(a+uv+1))*G;xz(2)*Y];
    end
    s=samples(k).stations; actual=[[s.X];[s.Y];[s.Z]];
    err=max(err,max(abs(actual-expected),[],'all'));
 end
end

function err=difference(buffer,M)
 err=norm(reshape(buffer,size(M))-M,'fro')/max(norm(M,'fro'),realmin);
end

function [xy,ij,t]=geometry(shape,d,q)
 if nargin<3,q=2;end
 if shape~="closed"
   t=1; ends=[80 -45;80 -60;0 -60;0 60;80 60;80 45]; xy=ends(1,:);
   for k=1:5,xy=[xy;ends(k,:)+(1:d)'/d.*diff(ends(k:k+1,:))];end %#ok<AGROW>
   ij=[(1:5*d)' (2:5*d+1)'];
 else
   t=4; xy=[];
   for side=0:3
      theta=-pi/2+(0:q-1)'*pi/(2*q);
      flat=[-45+(0:d-1)'*90/d,repmat(-83,d,1)];
      arc=[45+38*cos(theta),-45+38*sin(theta)];
      xy=[xy;[flat;arc]*[0 1;-1 0]^side]; %#ok<AGROW>
   end
   n=size(xy,1); ij=[(1:n)' [2:n 1]'];
 end
end

function [K,G,F,loads]=pencil(xy,ij,t,L,bc,m,name)
 n=size(xy,1); e=size(ij,1); node=[(1:n)' xy ones(n,5)]; elem=[(1:e)' ij repmat([t 100],e,1)];
 el=elemprop(node,elem,n,e); da=t*el(:,2); A=sum(da); i=ij(:,1); j=ij(:,2);
 center=da'*(xy(i,:)+xy(j,:))/(2*A); B=[ones(n,1),xy(:,2)-center(2),center(1)-xy(:,1)];
 u=(1-1/sqrt(3))/2; b1=(1-u)*B(i,:)+u*B(j,:); b2=u*B(i,:)+(1-u)*B(j,:);
 H=(b1'*(da.*b1)+b2'*(da.*b2))/2; moment=1/max(abs(B*(H\[0;1;0])));
 switch name
 case "axial",loads=[0,A,0];
 case "bend",loads=[0,0,moment];
 case "fixed",loads=[1000,0,moment];
 case "fixedZ",loads=[1000,0,0,1/max(abs(B*(H\[0;0;1])))];
 case "unstable",loads=[1e9,0,moment];
 case "prop",loads=[0,1000,50000];
 case "tension",loads=[0,-1000,50000];
 end
 if numel(loads)==3,loads(4)=0;end
 sigma=B*(H\loads(2:4)'); K=zeros(4*n*numel(m)); G=K; F=K;
 for z=1:e
    b=el(z,2); kl=klocal(210000,210000,.3,.3,210000/2.6,t,L,b,bc,m);
    [ke,ge]=trans(el(z,3),kl,kglocal(L,b,t*sigma(i(z)),t*sigma(j(z)),bc,m),m);
    [K,G]=assemble(K,G,ke,ge,i(z),j(z),n,m);
    if loads(1)~=0
      [~,fe]=trans(el(z,3),kl,kglocal(L,b,t*loads(1)/A,t*loads(1)/A,bc,m),m);
      [~,F]=assemble(zeros(size(K)),F,ke,fe,i(z),j(z),n,m);
    end
 end
end
