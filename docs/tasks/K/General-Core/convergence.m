function convergence(upstream,folder,manifest)
% Fixed physical resultants on all meshes. Only independent reference levels exceed order 240.
cases=readtable(manifest,'TextType','string');
cases=cases(cases.id==cases.shape+"-"+cases.load & cases.expected~="Order" & ~startsWith(cases.shape,"Custom"),:);
meshRows={};scanRows={};initialRows={};
for k=1:height(cases)
 s=cases(k,:); base=general_reference(upstream,folder,s);
 s.heldF=base.loads(1);s.heldN=base.loads(2);s.heldM=base.loads(3);
 if s.radius>0
    levels=[4 7;4 9;4 11;8 18];
 else
    levels=[7 0;9 0;11 0;18 0];
 end
 s.flat=levels(3,1);s.corner=levels(3,2);
 waves=40*250.^((0:32)'/32); waves(end)=10000;
 rows=repmat(s,33,1); rows.halfWave=waves;
 points=general_reference(upstream,folder,rows); roots=[points.root];
 for site=1:numel(waves)
    initialRows(end+1,:)={s.id,waves(site),roots(site),size(points(site).basis,2),site==1||site==numel(waves)}; %#ok<AGROW>
 end
 idx=find(roots(2:end-1)<roots(1:end-2) & roots(2:end-1)<roots(3:end))+1;
 anchors=[40; sqrt(40*10000);10000];
 for i=idx
    a=waves(i); best=points(i); lo=waves(i-1);hi=waves(i+1);
    for pass=1:4
       trial=repmat(s,9,1); trial.halfWave=exp(linspace(log(lo),log(hi),9))';
       result=general_reference(upstream,folder,trial);
       [value,j]=min([result.root],[],'omitnan');
       if ~isfinite(value),break,end
       next=trial.halfWave(j);
       scanRows(end+1,:)={s.id,waves(i),pass,a,next,value,abs(a/next-1),abs(best.root/value-1),score(best,result(j)),j==1 || j==9}; %#ok<AGROW>
       a=next; best=result(j);
       lo=trial.halfWave(max(1,j-1));hi=trial.halfWave(min(9,j+1));
    end
    anchors(end+1)=a; %#ok<AGROW>
 end
 for a=unique(anchors)'
    trial=repmat(s,4,1);trial.halfWave(:)=a;trial.flat=levels(:,1);trial.corner=levels(:,2);
    pts=general_reference(upstream,folder,trial);
    meshRows(end+1,:)={s.id,a,s.heldF,s.heldN,s.heldM,pts(3).root, ...
      abs(pts(1).root/pts(2).root-1),abs(pts(2).root/pts(3).root-1),abs(pts(3).root/pts(4).root-1), ...
      score(pts(1),pts(2)),score(pts(2),pts(3)),score(pts(3),pts(4))}; %#ok<AGROW>
 end
end
writetable(cell2table(initialRows,'VariableNames',{'id','a','lowestRoot','clusterDimension','endpoint'}),fullfile(folder,'initial-scan.csv'));
writetable(cell2table(meshRows,'VariableNames',{'id','a','fixedN','incrementN','incrementMx','root','change1','change2','vsReference','MAC1','MAC2','MACReference'}),fullfile(folder,'mesh.csv'));
writetable(cell2table(scanRows,'VariableNames',{'id','initialValley','pass','previousA','a','root','lengthChange','rootChange','MAC','endpoint'}),fullfile(folder,'scan.csv'));
end
function m=score(a,b)
m=NaN;
if ~isempty(a.basis) && size(a.basis,2)==size(b.basis,2),m=min(svd(a.basis'*b.basis))^2;end
end
