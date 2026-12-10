function audit_r32(actualDir,refDir,out)
% Independent reference comparison. No acceptance values are read from a DUT output.
if ~isfolder(out), mkdir(out); end
S=load(fullfile(refDir,'section.mat'));
rows={}; states={}; shapes={};
for file=dir(fullfile(actualDir,'*.json'))'
    r=jsondecode(fileread(fullfile(actualDir,file.name)));
    for i=1:numel(r.points)
        p=r.points(i); a=p.a;
        d=load(fullfile(refDir,sprintf('%s-%s.mat',r.load,num2hex(a))));
        E=d.K-d.F;
        states(end+1,:)={r.name,i-1,a,p.status,d.cholFlag,p.workingSet,p.jobCommit,r.elapsedMs}; %#ok<AGROW>
        if ~strcmp(p.status,'CertifiedModes')
            assert(isempty(p.modes),'Failed point with a mode'); continue
        end
        assert(d.cholFlag==0);
        positive=find(isfinite(d.lambda) & imag(d.lambda)==0 & real(d.lambda)>1e-12);
        [~,order]=sort(real(d.lambda(positive))); positive=positive(order);
        rr=sort(1./d.reciprocal(d.reciprocal>0)); modes=p.modes;
        assert(numel(positive)>=numel(modes));
        for k=1:numel(modes)
            m=modes(k); h=positive(k); lam=d.lambda(h);
            rv=real(d.right(:,h)); lv=real(d.left(:,h)); u=m.vector(:);
            err=@(v,b) abs(v-b)/max(realmin,abs(b));
            residual=@(K,G,v,l) norm(K*v-l*G*v)/((norm(K,'fro')+abs(l)*norm(G,'fro'))*norm(v));
            % Independent sorted reference gaps define near neighbours even if G3 certifies distinct roots.
            first=k; last=k;
            while first>1 && (modes(first).ClusterId==modes(first-1).ClusterId || d.lambda(positive(first))/d.lambda(positive(first-1))-1<=.001)
                first=first-1;
            end
            while last<numel(modes) && (modes(last).ClusterId==modes(last+1).ClusterId || d.lambda(positive(last+1))/d.lambda(positive(last))-1<=.001)
                last=last+1;
            end
            complete=last==numel(positive) || d.lambda(positive(last+1))/d.lambda(positive(last))-1>.001;
            group=first:last;
            angle=NaN; mac=abs(rv'*u)^2/(norm(rv)*norm(u))^2;
            if numel(group)>1
                Q=orth([modes(group).vector]); B=orth(real(d.right(:,positive(group))));
                assert(size(Q,2)==numel(group) && size(B,2)==numel(group));
                angle=asin(min(1,norm(B-Q*(Q'*B))));
            end
            nn=d.n0+lam*d.Nref; mm=lam*d.Mref;
            refStress=max(d.sf+lam*d.sigma);
            appStress=m.lambda*[r.ReferenceStress.NodalStresses.LongitudinalStressMpa]';
            if ~isempty(r.FixedStress), appStress=appStress+[r.FixedStress.NodalStresses.LongitudinalStressMpa]'; end
            errors=[err(m.lambda,lam) err(m.n,nn) err(m.mx,mm) err(max(appStress),refStress)];
            leftRes=residual(E',d.G',lv,lam); rightRes=residual(E,d.G,rv,lam);
            appRes=residual(E,d.G,u,m.lambda); rootSpread=err(rr(k),lam);
            good=all(errors<=.001) && m.mz==0 && max([leftRes rightRes appRes m.NormalizedResidual])<=1e-8 ...
                && complete && ((numel(group)==1 && mac>=.999) || (numel(group)>1 && angle<=1e-6)) && rootSpread<=.001;
            rows(end+1,:)={r.name,i-1,a,k,m.ClusterId,m.lambda,lam,m.n,nn,m.mx,mm,max(appStress),refStress, ...
                errors(1),max(errors),mac,angle,leftRes,rightRes,appRes,m.NormalizedResidual,rootSpread,good}; %#ok<AGROW>
            % Area-weighted fit to rigid in-plane translation/rotation; axial displacement
            % affine in x,z is extension/flexure, non-affine remainder includes warping.
            n=size(S.xy,1); ux=u(1:2:2*n); uz=u(2*n+1:2:end); vy=u(2:2:2*n);
            w=vecnorm(diff(S.xy),2,2); w=([w;0]+[0;w])/2; w=w/sum(w);
            x=S.xy(:,1)-sum(w.*S.xy(:,1)); z=S.xy(:,2)-sum(w.*S.xy(:,2));
            tx=w'*ux; tz=w'*uz;
            rot=sum(w.*(x.*(uz-tz)-z.*(ux-tx)))/sum(w.*(x.^2+z.^2));
            rigidX=tx-rot*z; rigidZ=tz+rot*x;
            distortion=sqrt(sum(w.*((ux-rigidX).^2+(uz-rigidZ).^2))/sum(w.*(ux.^2+uz.^2)));
            scTrans=hypot(tx-rot*(S.zs-S.zc),tz+rot*(S.xs-S.xc));
            twist=abs(rot)*sqrt(sum(w.*((S.xy(:,1)-S.xs).^2+(S.xy(:,2)-S.zs).^2)));
            P=[ones(n,1) x z]; warp=vy-P*((sqrt(w).*P)\(sqrt(w).*vy));
            warpRms=sqrt(sum(w.*warp.^2));
            sectorMac=(sum(w.*warp.*S.wn(:)))^2/max(realmin,sum(w.*warp.^2)*sum(w.*S.wn(:).^2));
            shapes(end+1,:)={r.name,i-1,a,k,scTrans,rot,twist,warpRms,sectorMac,distortion}; %#ok<AGROW>
        end
    end
end
saveTable(rows,{'run','index','a','mode','cluster','appLambda','refLambda','appN','refN','appMx','refMx','appSigma','refSigma','lambdaError','physicalError','mac','angle','refLeft','refRight','appOnRef','appMaxLR','refSpread','pass'},'roots');
saveTable(states,{'run','index','a','status','refChol','workerBytes','jobBytes','runMs'},'points');
saveTable(shapes,{'run','index','a','mode','translationAtShearCenter','rotation','twistRms','warpingRms','sectorialMac','distortionRatio'},'shapes');
    function saveTable(data,names,name)
        writetable(cell2table(data,'VariableNames',names),fullfile(out,[name '.csv']));
    end
end
