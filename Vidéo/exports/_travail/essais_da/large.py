"""Essai : le sillage comme courbe. Un battement d'aujourd'hui (30/10 m/s², g 3) et du 8 décembre (20/20 m/s² décroissants, g 6), à la même échelle."""
import cv2, numpy as np
import oiseaux; from oiseaux import *
def bat(ancien, tmax=6.):
    vy, vx, x, y, p, dt, r = 0., 6., 0., 0., 1., .01, []
    while len(r) * dt < tmax and y >= 0:
        if p > 1e-5:
            k = p if ancien else 1; vy += (20 if ancien else 30) * k * dt; vx += (20 if ancien else 10) * k * dt; vy = vy if ancien else min(vy, 5); p -= dt / .3
        vy = max(vy - (6 if ancien else 3) * dt, -8); vx = min(vx * (1 - .15 * dt), 12); x += vx * dt; y += vy * dt; r.append((x, y))
    return np.array(r)
a, n = bat(True), bat(False); print("8 déc. : monte %.2f m, %.1f s" % (a[:, 1].max(), len(a) * .01), "| aujourd'hui : %.2f m, %.1f s, %.1f m parcourus" % (n[:, 1].max(), len(n) * .01, n[-1, 0]))
W = 32.; k = L / W; ech = k * 1.0; f = lambda q: np.stack([150 + q[:, 0] * k, 760 - q[:, 1] * k], 1)
im = ciel(False)
class Plat:                                          # projection à plat
    def __call__(s, P): return np.asarray(P)[:, :2], np.full(len(P), 5.)
q = f(a)
for i in range(0, len(q) - 6, 12): cv2.line(im, tuple(int(v) for v in q[i]), tuple(int(v) for v in q[i + 6]), tuple(bvr("#B8B8B8")), 5, cv2.LINE_AA)
im = sillage(im, np.c_[f(n[:330]), np.zeros(330)], Plat(), large=1.6)
src, m = cv2.imread("src_28.png").astype(float), cv2.imread("masque_28.png")[..., :1].astype(float) / 255
for grossi, (cx, cy) in ((1, f(n[329:330])[0]), ):
    s = 1.93 * ech * grossi / 640; o, mm = cv2.resize(src[270:710, 500:1170], None, fx=s, fy=s, interpolation=cv2.INTER_AREA), cv2.resize(m[270:710, 500:1170], None, fx=s, fy=s, interpolation=cv2.INTER_AREA)[..., None]
    h, w = o.shape[:2]; y0, x0 = int(cy - h * .68), int(cx - w * .55); im[y0:y0 + h, x0:x0 + w] = im[y0:y0 + h, x0:x0 + w] * (1 - mm) + o * mm
cv2.imwrite("sillage_plan_large.png", np.clip(im, 0, 255).astype(np.uint8))
