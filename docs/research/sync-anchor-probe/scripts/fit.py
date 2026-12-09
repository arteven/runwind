#!/usr/bin/env python3
"""Least-squares fit of footage = T0 + (1 + k) * log over the own-cast anchors; prints T0, ppm, residuals."""
A = [  # (log s since dungeonstart, footage s, cue)
    (40.293, 11834.850, "Chain Heal cast bar"), (41.639, 11836.216, "Chain Lightning cast bar"),
    (43.043, 11837.600, "Chain Lightning cast bar restart"), (44.444, 11839.000, "Chain Lightning cast bar restart"),
    (304.916, 12099.466, "Chain Heal cast bar"), (310.909, 12105.466, "Healing Wave cast bar"),
    (602.675, 12397.233, "Healing Wave cast bar"),
    (1001.714, 12796.300, "Chain Heal cast bar"), (1004.596, 12799.166, "Chain Lightning cast bar"),
    (1006.363, 12800.950, "Chain Lightning restart"), (1010.951, 12805.533, "Chain Lightning cast bar"),
    (1341.832, 13136.433, "Chain Heal cast bar"), (1346.760, 13141.333, "Healing Wave cast bar"),
    (1354.093, 13148.683, "Chain Lightning cast bar"),
    (1669.656, 13464.250, "Lava Burst cast bar"), (1671.513, 13466.116, "Lightning Bolt cast bar"),
    (1678.876, 13473.483, "Lightning Bolt cast bar"), (1680.694, 13475.283, "Lightning Bolt restart"),
    (1682.489, 13477.083, "Lightning Bolt restart"),
]
B = [(29.809, 822.366), (32.217, 824.783), (33.383, 825.933), (34.757, 827.316), (38.539, 831.100),
     (39.418, 831.966), (40.496, 833.050), (41.623, 834.183), (42.741, 835.300), (43.845, 836.416), (44.984, 837.533),
     (600.315, 1392.833), (601.309, 1393.850), (602.756, 1395.283), (604.764, 1397.283), (608.614, 1401.133),
     (611.943, 1404.466),
     (1000.057, 1792.550), (1001.462, 1793.950), (1002.516, 1795.000), (1004.265, 1796.766), (1007.863, 1800.400),
     (1433.290, 2225.750), (1435.865, 2228.316), (1437.274, 2229.750), (1438.451, 2230.916), (1439.514, 2231.983),
     (1629.225, 2421.683), (1630.640, 2423.100), (1632.049, 2424.500), (1633.472, 2425.933), (1635.275, 2427.766),
     (1637.085, 2429.583), (1638.176, 2430.633), (1639.158, 2431.616), (1641.878, 2434.333), (1643.301, 2435.750)]


def fit(pts):
    n = len(pts)
    xs = [p[0] for p in pts]; ys = [p[1] - p[0] for p in pts]  # y = footage - log = T0 + k*log
    mx, my = sum(xs) / n, sum(ys) / n
    k = sum((x - mx) * (y - my) for x, y in zip(xs, ys)) / sum((x - mx) ** 2 for x in xs)
    t0 = my - k * mx
    res = [y - (t0 + k * x) for x, y in zip(xs, ys)]
    const = [y - my for y in ys]
    return t0, k, res, my, const


for name, pts in (("A", A), ("B", B)):
    t0, k, res, my, const = fit(pts)
    early = [p[1] - p[0] for p in pts if p[0] < 60]
    print(f"{name}: n={len(pts)} fit T0={t0:.3f} slope={k*1e6:+.1f} ppm  max|res|={max(abs(r) for r in res)*1000:.0f} ms"
          f"  rms={(sum(r*r for r in res)/len(res))**0.5*1000:.0f} ms")
    print(f"   early-only T0 mean={sum(early)/len(early):.3f} (n={len(early)}, spread {1000*(max(early)-min(early)):.0f} ms)")
    print(f"   single constant (mean) {my:.3f}: max|res|={max(abs(c) for c in const)*1000:.0f} ms;"
          f" early-anchored max err at end={1000*abs((pts[-1][1]-pts[-1][0]) - sum(early)/len(early)):.0f} ms")
