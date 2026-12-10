function field=st170_common_field(xy,v,straight,corner)
% Common translation field at 48 quadrature midpoints per straight or corner region.
n=size(xy,1); U=v(1:2:2*n,:); V=v(2:2:2*n,:); W=v(2*n+1:2:end,:); R=v(2*n+2:2:end,:);
field=zeros(8*48*3,size(v,2)); base=0;
for region=0:7
 if mod(region,2)==0,count=straight;else,count=corner;end
 for q=1:48
    s=(q-.5)*count/48; i=base+floor(s)+1;j=mod(i,n)+1;eta=s-floor(s);
    delta=xy(j,:)-xy(i,:);width=norm(delta);c=delta(1)/width;sn=delta(2)/width;
    ids=[i,j];ut=c*U(ids,:)+sn*W(ids,:);wn=-sn*U(ids,:)+c*W(ids,:);
    tang=[1-eta,eta]*ut;axial=[1-eta,eta]*V(ids,:);
    normal=[1-3*eta^2+2*eta^3,3*eta^2-2*eta^3]*wn+width*[eta-2*eta^2+eta^3,eta^3-eta^2]*R(ids,:);
    field(3*(region*48+q-1)+(1:3),:)=sqrt(width*count/48)*[c*tang-sn*normal;axial;sn*tang+c*normal];
 end
 base=base+count;
end
end
