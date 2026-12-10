function middle_points(upstream,review,out)
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,bc]=modelData(upstream);
assert(strcmp(bc,'S-S') && abs(prop(2)-210000)<1e-8 && abs(prop(4)-.3)<1e-12);
anchors=readtable(fullfile(review,'layout-anchors.csv'),'TextType','string');
loads=readtable(fullfile(review,'held-loads.csv'),'TextType','string');
a=sqrt(40*10000);
targets=anchors(abs(anchors.a-a)<1e-8 & anchors.vsFinest>.005,:);
assert(height(targets)==4 && isequal(sort(targets.t(targets.load=="axial")),[2;3.14159;4]) ...
    && isequal(targets.t(targets.load=="propPlus"),2));
rows={};
for k=1:height(targets)
    old=targets(k,:); t=old.t;
    li=1; if old.load=="propPlus", li=5; end
    base=model(t,allSegments([5 5 10]));
    [F,N,M]=loadings(base,li);
    held=loads(loads.t==t & loads.load==old.load,:);
    assert(height(held)==1 && F==held.fixedN && abs(N/held.incrementN-1)<1e-12 ...
        && abs(M-held.incrementMx)<1e-8);
    ref=solve(model(t,allSegments([16 16 26])),a,li,base,prop,bc);
    assert(abs(ref.root/old.root672-1)<1e-9);
    % Equal counts on all four walls. Shift a fixed node budget between
    % flats and corners across routes, adding one chord per corner per level.
    for flats=[3 4 5 7 9]
        previous=[];
        for total=[13 14 15]
            arcs=total-flats;
            counts=allSegments([flats flats arcs]);
            r=solve(model(t,counts),a,li,base,prop,bc);
            change=NaN; mac=NaN;
            if ~isempty(previous)
                change=abs(previous.root/r.root-1);
                mac=similarity(previous.field,r.field);
            end
            refMAC=similarity(r.field,ref.field);
            rows(end+1,:)={t,old.load,a,F,N,M,flats,arcs,sumOrder(counts),r.root,old.root672, ...
                change,abs(r.root/old.root672-1),mac,refMAC,r.dimension,ref.dimension, ...
                r.residual,r.forceResidual,ref.residual,ref.forceResidual};
            previous=r;
        end
    end
end
names={'t','load','halfWaveMm','fixedN','incrementN','incrementMx','flat','corner','order','root', ...
    'archived672','change','vs672','MACPrevious','MAC672','dimension','dimension672', ...
    'residual','forceResidual','residual672','forceResidual672'};
results=cell2table(rows,'VariableNames',names);
writetable(results,fullfile(out,'points.csv'));
candidate=results(results.flat==3,:);
assert(height(candidate)==12 && all(candidate.change(candidate.order>208)<=.005) ...
    && all(candidate.vs672(candidate.order==240)<=.005),'Four-point convergence failed.');
assert(all(candidate.dimension==candidate.dimension672) && all(candidate.MAC672>=.999) ...
    && all(candidate.MACPrevious(candidate.order>208)>=.999),'Lowest-mode identity changed.');
end
