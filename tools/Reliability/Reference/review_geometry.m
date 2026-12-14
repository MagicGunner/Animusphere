function m=review_geometry(name,p,q)
if name=="A"
    t=1; tips=[80 -45;80 -60;0 -60;0 60;80 60;80 45];
    xy=interp1((0:5)',tips,(0:.25:5)');
    i=(1:20)';j=i+1;
elseif name=="C"
    % C200 x 75 x 20 x 2.5, R5 outside. Midline starts at the lower lip.
    t=2.5; r=5-t/2; h=100-t/2; w=75-t;
    flat=@(a,b) a+(0:p-1)'/p.*(b-a);
    arc=@(c,a) c+r*[cos(a-(0:q-1)'*pi/(2*q)),sin(a-(0:q-1)'*pi/(2*q))];
    xy=[flat([w,-80],[w,-95]);arc([w-r,-95],0);flat([w-r,-h],[r,-h]); ...
        arc([r,-95],-pi/2);flat([0,-95],[0,95]);arc([r,95],pi); ...
        flat([r,h],[w-r,h]);arc([w-r,95],pi/2);flat([w,95],[w,80]);w,80];
    i=(1:size(xy,1)-1)'; j=i+1;
else
    t=4;xy=[];
    for side=0:3
        theta=-pi/2+(0:q-1)'*pi/(2*q);
        flat=[-45+(0:p-1)'*90/p,repmat(t/2-85,p,1)];
        corner=[45+(40-t/2)*cos(theta),-45+(40-t/2)*sin(theta)];
        xy=[xy;[flat;corner]*[0 1;-1 0]^side]; %#ok<AGROW>
    end
    i=(1:size(xy,1))';j=[2:size(xy,1),1]';
end
n=size(xy,1);node=[(1:n)' xy ones(n,5)];elem=[i i j t*ones(size(i)) 100*ones(size(i))];
el=elemprop(node,elem,n,numel(i)); da=t*el(:,2);area=sum(da);
center=da'*(xy(i,:)+xy(j,:))/(2*area);
% Midline integration with two Gauss points, exact for quadratic products.
u=(1-1/sqrt(3))/2;
v=(1-u)*xy(i,:)+u*xy(j,:)-center;
w=u*xy(i,:)+(1-u)*xy(j,:)-center;
H=(v'*(da.*v)+w'*(da.*w))/2;
m=struct('n',n,'t',t,'xy',xy,'el',el,'elem',elem,'center',center,'area',area,'I',[H(2,2),H(1,1),H(1,2)]);
end
