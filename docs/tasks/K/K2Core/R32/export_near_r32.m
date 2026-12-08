function export_near_r32(actualDir,refDir,out)
r=jsondecode(fileread(fullfile(actualDir,'axial-crossing.json')));
gap=Inf;
for p=r.points(:)'
    d=load(fullfile(refDir,sprintf('axial-%s.mat',num2hex(p.a))));
    pos=find(isfinite(d.lambda) & imag(d.lambda)==0 & real(d.lambda)>1e-12);
    [lam,j]=sort(real(d.lambda(pos))); cur=lam(2)/lam(1)-1;
    if cur<gap
        gap=cur; selected=pos(j(1:2));
        witness=struct('a',p.a,'K',d.K-d.F,'G',d.G,'lambda',lam(1:2), ...
            'left',real(d.left(:,selected))','right',real(d.right(:,selected))','observed',[p.modes(1:2).vector]');
    end
end
fid=fopen(fullfile(out,'near-reference.json'),'w'); fprintf(fid,'%s',jsonencode(witness)); fclose(fid);
end
