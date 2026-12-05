"""Independent strain-energy quadrature, limited to C's free isotropic strips.
Linear in-plane and cubic Hermite transverse interpolation. Length units as input.
"""
import numpy as np
from compare import errors, require


def gauss(n):
    x, w = np.polynomial.legendre.leggauss(n)
    return (1+x)/2, w/2


def waves(bc, m, length, xi):
    m = np.array(m)[:, None]
    if bc == "S-S":
        parts = [(1, m, 0)]
    elif bc == "C-C":
        parts = [(.5, m-1, 1), (-.5, m+1, 1)]
    elif bc == "S-C":
        parts = [(1, m+1, 0), (1+1/m, m, 0)]
    else:
        raise ValueError(bc)
    return [sum(c * (np.pi*j/length)**d * np.sin(np.pi*(j*xi+(phase+d)/2))
                for c, j, phase in parts) for d in range(3)]


def assemble(prop, nodes, elements, length, bc, m, integrals=None, samples=None, mode=None):
    _, ex, ey, nu, vy, shear = prop
    require(ex == ey and nu == vy, "material")
    e = ex/(1-nu*nu)
    nodes = np.asarray(nodes)
    count = len(nodes)
    n = 4*count*len(m)
    k, g = np.zeros((2, n, n))
    xi, wy = gauss(48)
    y, dy, ddy = waves(bc, m, length, xi)
    f = length/(np.pi*np.array(m)[:, None])
    if integrals:
        for i, (a, b) in enumerate([(y,y), (ddy,y), (y,ddy), (ddy,ddy), (dy,dy)], 1):
            errors(np.atleast_2d(integrals[f"I{i}"]), (a*wy) @ b.T * length, atol=1e-11)
    if samples:
        sy, sd, _ = waves(bc, m, length, np.array(samples["xiPoints"]))
        errors(np.atleast_2d(samples["funcUWR"]), sy, atol=1e-13)
        errors(np.atleast_2d(samples["funcV"]), sd*f, atol=1e-13)
        dofs = mode.reshape(len(m), 2, count, 2)
        for axis, (block, slot, wave) in zip("xyz", [(0,0,sy), (0,1,sd*f), (1,0,sy)]):
            errors(samples["nodalD"+axis], dofs[:,block,:,slot].T @ wave, atol=1e-12)
    data = {}
    x, wx = gauss(4)
    for idx, i, j, t, material in elements:
        require(material == prop[0], "material ID")
        i, j = int(i)-1, int(j)-1
        delta = nodes[j,1:3]-nodes[i,1:3]
        b = np.linalg.norm(delta)
        c, s = delta/b
        rot = np.eye(8)
        for pair in ([0,4], [2,6]):
            rot[np.ix_(pair,pair)] = [[c,-s], [s,c]]
        rot = np.kron(np.eye(len(m)), rot)
        ids = [4*l*count + 2*h*count + 2*u + z for l in range(len(m))
               for h in range(2) for u in (i,j) for z in range(2)]
        if samples:
            a = (mode[ids] @ rot).reshape(-1,8)
            u = (a[:,0]+a[:,2])/2
            v = (a[:,1]+a[:,3])/2
            w = (a[:,4]+a[:,6])/2 + b*(a[:,5]-a[:,7])/8
            for axis, mid in zip("xyz", [(c*u-s*w) @ sy, v @ (sd*f), (s*u+c*w) @ sy]):
                errors(samples["stripMidpointD"+axis][int(idx)-1], mid, atol=1e-12)
        h = np.array([[1,0,-3,2], [0,b,-2*b,b], [0,0,3,-2], [0,0,-b,b]])
        h0,h1,h2 = [np.polynomial.polynomial.polyval(
            x, np.polynomial.polynomial.polyder(h.T, d))/b**d for d in range(3)]
        line = np.array([1-x,x])
        slope = np.array([-np.ones_like(x),np.ones_like(x)])/b

        def basis(cols, lateral, axial):
            table = np.zeros((len(m),8,len(x),len(xi)))
            table[:,cols,:,:] = lateral[None,:,:,None]*axial[:,None,None,:]
            return table.reshape(8*len(m),-1)

        area = (wx[:,None]*wy*b*length).ravel()
        stress = nodes[[i,j],7] @ line
        load = np.repeat(stress,len(xi))*area*t
        U,V,W = [0,2], [1,3], [4,5,6,7]
        uy,vy1,wy1 = basis(U,line,dy), basis(V,line,f*ddy), basis(W,h0,dy)
        kg = sum((a*load) @ a.T for a in (uy,vy1,wy1))

        def energy(a,d,q):
            return e*((a*area) @ (a+nu*d).T + (d*area) @ (d+nu*a).T) + shear*(q*area) @ q.T

        ke = t*energy(basis(U,slope,y), vy1, uy+basis(V,slope,f*dy))
        ke += t**3/12*energy(basis(W,h2,y), basis(W,h0,ddy), 2*basis(W,h1,dy))
        ge,gg = rot @ ke @ rot.T, rot @ kg @ rot.T
        data[idx] = dict(kLocal=ke, kgLocal=kg, kGlobal=ge, kgGlobal=gg)
        k[np.ix_(ids,ids)] += ge
        g[np.ix_(ids,ids)] += gg
    return k,g,data
