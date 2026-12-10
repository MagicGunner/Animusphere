function physics_r32(actualDir,refDir,out)
% Elastic thin-wall, fork supported m=1 illustration on the sampled half-wave.
% No member length or project unbraced length is inferred.
S=load(fullfile(refDir,'section.mat')); E=S.prop(2); G=S.prop(6);
ex=S.xs-S.xc; ez=S.zs-S.zc; r02=(S.Ix+S.Iz)/S.A+ex^2+ez^2;
assert(abs(ez)<1e-8 && abs(S.Ixz)<1e-8 && S.Iz<S.Ix);
rows={}; groups={};
for file=dir(fullfile(actualDir,'*.json'))'
    r=jsondecode(fileread(fullfile(actualDir,file.name)));
    for i=1:numel(r.points)
        p=r.points(i); a=p.a;
        if isempty(p.modes), continue; end
        if strcmp(r.load,'axial')
            weak=pi^2*E*S.Iz/a^2; strong=pi^2*E*S.Ix/a^2;
            torsion=(G*S.J+pi^2*E*S.Cw/a^2)/r02;
            coupled=sort(roots([1-ex^2/r02,-(strong+torsion),strong*torsion]));
            predicted=sort([weak;coupled]); observed=[p.modes(1:3).n]';
            for j=1:3
                rows(end+1,:)={r.name,a,j,observed(j),predicted(j),observed(j)/predicted(j)-1,'N'}; %#ok<AGROW>
            end
        elseif strcmp(r.load,'bending') && a>=3000
            lateral=pi/a*sqrt(E*S.Iz*(G*S.J+pi^2*E*S.Cw/a^2));
            rows(end+1,:)={r.name,a,1,p.modes(1).mx,lateral,p.modes(1).mx/lateral-1,'Nmm'}; %#ok<AGROW>
        end
    end
    if isempty(r.SignatureScan) || ~isfield(r.SignatureScan,'LongWavelength'), continue; end
    tracks=r.SignatureScan.LongWavelength.Branches;
    for t=1:numel(tracks)
        for obs=tracks(t).Observations(:)'
            idx=obs.OriginalLengthIndex; members=obs.OriginalModeNumbers;
            if numel(members)<2, continue; end
            p=r.points(idx+1); d=load(fullfile(refDir,sprintf('%s-%s.mat',r.load,num2hex(p.a))));
            pos=find(isfinite(d.lambda) & imag(d.lambda)==0 & real(d.lambda)>1e-12);
            [~,order]=sort(real(d.lambda(pos))); pos=pos(order);
            U=orth([p.modes(members).vector]); V=orth(real(d.right(:,pos(members))));
            assert(size(U,2)==numel(members) && size(V,2)==numel(members));
            angle=asin(min(1,norm(V-U*(U'*V))));
            groups(end+1,:)={r.name,idx,p.a,tracks(t).TrackId,mat2str(members(:)'),angle,angle<=1e-6}; %#ok<AGROW>
        end
    end
end
writetable(cell2table(rows,'VariableNames',{'run','a','mode','app','thinWall','relativeDifference','unit'}),fullfile(out,'analytical.csv'));
writetable(cell2table(groups,'VariableNames',{'run','index','a','track','members','angle','pass'}),fullfile(out,'clusters.csv'));
end
