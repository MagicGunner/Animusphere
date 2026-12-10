function refinement_r2(reference,out)
% Track the finest mesh's lowest isolated branch using independent CUFSM shapes.
rows={};
for name=["small","large"]
    grids=arrayfun(@(n) load(fullfile(reference,name+"-n"+n+".mat")), [3 4 6]);
    for j=1:numel(grids(3).lengths)
        shapes=arrayfun(@(g) sampled(g,j), grids,'UniformOutput',false);
        fine=1;
        for k=[2 1]
            correlation=abs(shapes{k+1}'*shapes{k}).^2;
            [scores,indices]=sort(correlation(fine,:),'descend');
            coarse=indices(1);
            [~,reverse]=max(correlation(:,coarse));
            coarseRoot=grids(k).curve{j}(coarse,2);
            fineRoot=grids(k+1).curve{j}(fine,2);
            n=[3 4 6];
            rows(end+1,:)={name,grids(k).lengths(j),n(k),n(k+1),coarse,fine,coarseRoot,fineRoot, ...
                (coarseRoot-fineRoot)/fineRoot,scores(1),scores(2),reverse==fine}; %#ok<AGROW>
            fine=coarse;
        end
    end
end
T=cell2table(rows,'VariableNames',{'mesh','a_mm','coarse_n','fine_n','coarse_mode','fine_mode', ...
    'coarse_lambda','fine_lambda','relative_to_finer','shape_MAC','runner_up_MAC','reciprocal'});
writetable(T,fullfile(out,'refinement.csv'));
end

function field=sampled(g,j)
% 48 common midpoints per physical plate; integrate displacement amplitudes
% with arc-length weights. Use the local strip frame, not rotation as a translation.
v=g.shapes{j};
xy=g.node(:,2:3);
numNodes=size(xy,1);
n=(numNodes-1)/5;
U=v(1:2:2*numNodes,:); V=v(2:2:2*numNodes,:);
W=v(2*numNodes+1:2:end,:); R=v(2*numNodes+2:2:end,:);
samples=48;
field=zeros(5*samples*3,size(v,2));
for plate=0:4
    for q=1:samples
        s=(q-0.5)*n/samples;
        i=plate*n+floor(s)+1;
        eta=s-floor(s);
        delta=xy(i+1,:)-xy(i,:);
        width=norm(delta);
        c=delta(1)/width; sn=delta(2)/width;
        ends=i:i+1;
        ut=c*U(ends,:)+sn*W(ends,:);
        wn=-sn*U(ends,:)+c*W(ends,:);
        tangential=[1-eta,eta]*ut;
        axial=[1-eta,eta]*V(ends,:);
        normal=[1-3*eta^2+2*eta^3,3*eta^2-2*eta^3]*wn + ...
            width*[eta-2*eta^2+eta^3,eta^3-eta^2]*R(ends,:);
        rows=3*(plate*samples+q-1)+(1:3);
        field(rows,:)=sqrt(width*n/samples)*[c*tangential-sn*normal;axial;sn*tangential+c*normal];
    end
end
field=field./vecnorm(field);
end
