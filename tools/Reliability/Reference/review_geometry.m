function m=review_geometry(name,p,q,dims)
if name=="A"
    t=1; tips=[80 -45;80 -60;0 -60;0 60;80 60;80 45];
    xy=interp1((0:5)',tips,(0:.25:5)');
    i=(1:20)';j=i+1;
elseif name=="C"
    % Height, width, lip, thickness and outside radius. Midline starts at the lower lip.
    if nargin<4,dims=[200,75,20,2.5,5];end
    t=dims(4); r=dims(5)-t/2; h=dims(1)/2-t/2; w=dims(2)-t;
    lip=dims(1)/2-dims(3); flange=h-r;
    flat=@(a,b) a+(0:p-1)'/p.*(b-a);
    arc=@(c,a) c+r*[cos(a-(0:q-1)'*pi/(2*q)),sin(a-(0:q-1)'*pi/(2*q))];
    xy=[flat([w,-lip],[w,-flange]);arc([w-r,-flange],0);flat([w-r,-h],[r,-h]); ...
        arc([r,-flange],-pi/2);flat([0,-flange],[0,flange]);arc([r,flange],pi); ...
        flat([r,h],[w-r,h]);arc([w-r,flange],pi/2);flat([w,flange],[w,lip]);w,lip];
    i=(1:size(xy,1)-1)'; j=i+1;
else
    if nargin<4,dims=[170,0,0,4,40];end
    t=dims(4);xy=[];half=dims(1)/2;span=half-dims(5);r=dims(5)-t/2;
    for side=0:3
        theta=-pi/2+(0:q-1)'*pi/(2*q);
        flat=[-span+(0:p-1)'*(2*span)/p,repmat(t/2-half,p,1)];
        corner=[span+r*cos(theta),-span+r*sin(theta)];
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
