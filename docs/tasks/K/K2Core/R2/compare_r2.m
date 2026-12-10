function compare_r2(reference,actual,out)
% Compare only corresponding directed meshes; the independent MAT files are read-only.
if ~isfolder(out), mkdir(out); end
points={}; roots={}; ok=true;
for name=["small-n3","small-n4","small-n6","large-n3","large-n4","large-n6"]
    ref=load(fullfile(reference,name+".mat"));
    assert(strcmp(ref.upstreamCommit,'ab449cef8d05bb489df591d2e5b4e74571a793f5') && ...
        strcmp(ref.BC,'S-S') && all(cellfun(@(terms) isequal(terms,1),ref.m_all)));
    for j=1:numel(ref.lengths)
        a=ref.lengths(j);
        d=jsondecode(fileread(fullfile(actual,name+"-"+a+".json")));
        xy=[[d.Nodes.XMm]' [d.Nodes.ZMm]'];
        [matched,order]=ismembertol(ref.node(:,2:3),xy,1e-10,'ByRows',true,'DataScale',1);
        n=size(xy,1);
        assert(all(matched) && numel(unique(order))==n && n==size(ref.node,1));
        ids=[d.Nodes.Id]; assert(numel(unique(ids))==n);
        nodeIds=ids(order);
        assert(isequal([d.Strips.StartNodeId],nodeIds(ref.elem(:,2))) && ...
            isequal([d.Strips.EndNodeId],nodeIds(ref.elem(:,3))) && all([d.Strips.ThicknessMm]'==ref.elem(:,4)));
        flags=[d.Nodes.DofFlags]; stress=d.ReferenceStress.NodalStresses;
        [found,sidx]=ismember(nodeIds,[stress.NodeId]); assert(all(found));
        assert(all([flags.FreeU] & [flags.FreeV] & [flags.FreeW] & [flags.FreeR]) && all(ref.node(:,4:7)==1,'all'));
        assert(max(abs([stress(sidx).LongitudinalStressMpa]'-ref.node(:,8))) < 1e-12);
        mat=d.Material;
        assert(max(abs([mat.ExMpa mat.EyMpa mat.NuX mat.NuY mat.ShearModulusMpa]-ref.prop(2:6))) < 1e-9);
        assert(all(strcmp({d.Strips.MaterialId},mat.Id)) && d.CentroidalLoading.MomentXMxNmm==0 && d.CentroidalLoading.MomentZMzNmm==0);
        area=sum(vecnorm(ref.node(ref.elem(:,2),2:3)-ref.node(ref.elem(:,3),2:3),2,2).*ref.elem(:,4));
        assert(abs(d.CentroidalLoading.AxialForceN-area)<1e-10);
        % CUFSM membrane pairs followed by bending pairs, each in node order.
        pair=reshape([2*order'-1;2*order'],[],1); perm=[pair;2*n+pair];
        K=reshape(d.K,4*n,4*n); G=reshape(d.Kg,4*n,4*n);
        if strcmp(d.storage,'RowMajor'), K=K'; G=G'; end
        K=K(perm,perm); G=G(perm,perm); kr=ref.K{j}; gr=ref.Kg{j};
        kd=norm(K-kr,'fro')/norm(kr,'fro'); gd=norm(G-gr,'fro')/norm(gr,'fro');
        pass=kd<=1e-12 && gd<=1e-12 && strcmp(d.status,'Passed');
        lowest=NaN; rel=NaN; minMac=NaN; maxAngle=NaN; maxR=NaN; maxL=NaN;
        if strcmp(d.status,'Passed')
            modes=d.modes; lams=[modes.LoadFactorLambda]'; cls=[modes.ClusterId]';
            er=ref.curve{j}(:,2); vr=ref.shapes{j}; V=[modes.vector]; V=V(perm,:);
            count=numel(lams);
            assert(count>=10 && numel(er)>count && all(diff(er)>=0));
            % Inspect the independent CUFSM spectrum on both sides of the requested boundary.
            boundary=10;
            while boundary<numel(er) && abs(er(boundary+1)-er(boundary))<=1e-6*abs(er(boundary+1))
                boundary=boundary+1;
            end
            assert(count==boundary);
            er=er(1:count); vr=vr(:,1:count);
            assert(size(V,1)==4*n && numel(lams)==numel(er) && all(diff(lams)>=0) && all(lams>0));
            assert(isequal([modes.ModeIndex],1:numel(er)));
            lowest=lams(1); rel=abs(lowest-er(1))/abs(er(1));
            r=zeros(size(er)); l=r; mac=nan(size(er)); angle=mac;
            for i=1:numel(er)
                di=d.diagnostics;
                ix=strcmp({di.EntityId},num2str(i));
                r(i)=di(ix & strcmp({di.Code},'K2.RightResidual')).NumericValue;
                l(i)=di(ix & strcmp({di.Code},'K2.LeftResidual')).NumericValue;
                audit=norm(kr*V(:,i)-lams(i)*gr*V(:,i))/((norm(kr,'fro')+abs(lams(i))*norm(gr,'fro'))*norm(V(:,i)));
                assert(abs(modes(i).NormalizedResidual-max(r(i),l(i)))<1e-20);
                assert(abs(modes(i).CriticalAxialForceN-lams(i)*area)<=1e-12*lams(i)*area);
                pass=pass && abs(lams(i)-er(i))<=1e-3*abs(er(i)) && audit<=1e-8 && max(r(i),l(i))<=1e-8;
                idx=find(cls==cls(i));
                % Cross-check the independently computed neighbor gaps before using a published cluster.
                near=abs(er-er(i))<=1e-6*max(abs(er),abs(er(i)));
                assert(isequal(find(near),idx));
                if numel(idx)==1
                    mac(i)=abs(vr(:,i)'*V(:,i))^2/(norm(vr(:,i))^2*norm(V(:,i))^2);
                    pass=pass && mac(i)>=0.999;
                else
                    assert(rank(vr(:,idx))==numel(idx) && rank(V(:,idx))==numel(idx));
                    [q1,~]=qr(vr(:,idx),0); [q2,~]=qr(V(:,idx),0);
                    angle(i)=asin(min(1,norm(q2-q1*(q1'*q2),2)));
                    pass=pass && angle(i)<=1e-6;
                end
                roots(end+1,:)={name,a,i,cls(i),er(i),lams(i),r(i),l(i),audit,mac(i),angle(i)}; %#ok<AGROW>
            end
            minMac=min(mac,[],'omitnan'); maxAngle=max(angle,[],'omitnan'); maxR=max(r); maxL=max(l);
            pass=pass && rel<=1e-3;
        end
        actualK=sha(K); actualG=sha(G);
        if strcmp(d.status,'Passed')
            identity=d.diagnostics(strcmp({d.diagnostics.Code},'K2.MatrixIdentity')).Reason;
            % Editor fixtures retain physical order after resolving external IDs.
            assert(contains(identity,['K=' actualK ' Kg=' actualG ' ']));
        end
        points(end+1,:)={name,a,n,ref.curve{j}(1,2),lowest,rel,kd,gd,minMac,maxAngle,maxR,maxL,sha(kr),sha(gr),actualK,actualG,pass}; %#ok<AGROW>
        ok=ok && pass;
    end
end
writetable(cell2table(points,'VariableNames',{'mesh','a_mm','nodes','CUFSM_lambda1','actual_lambda1','relative_error','K_relF','Kg_relF','min_MAC','max_cluster_angle_rad','max_right','max_left','MATLAB_K_SHA256','MATLAB_Kg_SHA256','actual_K_SHA256','actual_Kg_SHA256','passed'}),fullfile(out,'points.csv'));
writetable(cell2table(roots,'VariableNames',{'mesh','a_mm','mode','cluster','CUFSM_lambda','actual_lambda','right','left','independent_right','MAC','cluster_angle_rad'}),fullfile(out,'roots.csv'));
assert(ok,'K2:comparison','A comparison gate failed; inspect the tables.');
end

function h=sha(matrix)
path=tempname; f=fopen(path,'wb','ieee-le'); assert(f>=0);
cleanup=onCleanup(@() delete(path)); %#ok<NASGU>
fwrite(f,matrix,'double'); fclose(f);
[status,report]=system(sprintf('certutil -hashfile "%s" SHA256',path));
h=lower(regexp(report,'(?im)^[0-9a-f]{64}(?=\s*$)','match','once')); assert(status==0 && ~isempty(h));
end
