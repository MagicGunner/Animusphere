import unittest
import numpy as np
import compare as n


class Faults(unittest.TestCase):
    def test_fields(self):
        n.errors(2., 2.+1e-10, atol=0)
        n.errors([0], [1e-11], atol=1e-10)
        for ref, got in [([1, 2], [-1, -2]), (1, 25.4), (0, np.nan),
                         (np.diag([1, 2]), np.diag([2, 1])), ([1], [[1]])]:
            with self.assertRaises(ValueError):
                n.errors(ref, got, atol=0)
        with self.assertRaises(ValueError):
            n.metadata(("in", "UVWR"), ("mm", "UWVR"))

    def test_roots(self):
        self.assertEqual(n.quotient(1, 1e-16), 1e16)
        self.assertEqual(n.quotient(-2, 0), np.inf)
        for pair in [(0, 0), (1j, 2), (np.nan, 2), (1e300, 1e-300)]:
            with self.assertRaises(ValueError):
                n.quotient(*pair)
        for r in [[1], [1, 2, 2], [1, 1], [2, 1], [-1, 2], [1, np.inf],
                  [1, 2.0021], [1, np.nan]]:
            with self.assertRaises(ValueError):
                n.match([1, 2], r)
        with self.assertRaises(ValueError):
            n.match([1e-12], [1.0001e-12])

    def test_subspace(self):
        v = np.eye(3)
        w = [1, 2, 3]
        rotated = np.array([[1, 1, 0], [-1, 1, 0], [0, 0, -1e280]])
        for gap in [0, 2e-8]:
            r = [1, 1+gap, 3]
            self.assertEqual(n.prefix(r, 1), 2)
            n.modes(r, v, rotated, w)
            for bad in [v[:, [0, 0, 2]], v[:, :2], v[:, [0, 2, 1]], 0*v]:
                with self.assertRaises(ValueError):
                    n.modes(r, v, bad, w)
        with self.assertRaises(ValueError):
            n.modes([1, 1.0002, 3], v, v[:, [1, 0, 2]], w)

    def test_polynomial(self):
        from box_certificate import polynomial, exact_rank
        k = np.diag([2., 3., 4.])
        g = np.diag([1., 2.**-52, 0.])
        degree, p, _ = polynomial(k,g)
        self.assertEqual(degree, 2)
        self.assertEqual(p(3*2**52), 0)
        self.assertEqual(p(2), 0)
        self.assertEqual(p(0), 24)
        self.assertEqual(exact_rank([[1., 2.], [2., 4.]]), 1)
        # Row swap and a singular evaluation point.
        _, det, _ = polynomial(np.array([[0., 1.], [1., 0.]]), np.eye(2))
        self.assertEqual(det(3), 8)

    def test_false_publication(self):
        from backend import check
        k = np.eye(2)
        row = dict(name="duplicate",selected=[1,1],missing=0,status="Completed",
                   candidates=[dict(root=1,kind="AcceptedPositiveReal",residual=0,
                                    cluster=1,vector=v) for v in k.tolist()])
        check(row,k,k,1,np.ones(2),k)
        for bad in [dict(selected=[1]),dict(missing=1),dict(status="Failed")]:
            with self.assertRaises(ValueError):
                check(dict(row,**bad),k,k,1,np.ones(2),k)
        row["candidates"][1]["cluster"] = 2
        with self.assertRaises(ValueError):
            check(row,k,k,1,np.ones(2),k)

    def test_original_residual(self):
        for scale in (1e-250, 1., 1e250):
            k, g = np.eye(3)*scale, np.diag([1, 1e-16, 0])*scale
            n.check_pairs(k, g, [1, 1e16, np.inf], np.eye(3))
        with self.assertRaises(ValueError):
            n.residual(k, g*0, np.inf, [0, 0, 1])
        with self.assertRaises(ValueError):
            n.check_pairs([[1, 1e-5], [-1e-5, 1]], np.eye(2), [1, 1], np.eye(2))
        self.assertAlmostEqual(n.residual([[2]], [[1]], 1, [7]), 1/3)


if __name__ == "__main__":
    unittest.main()
