"""Siting maps (T2.14; from the siting audit's siting_audit.py, floorplan-refs/22): draws each world SitingTest dumped (--out=DIR).
python siting_maps.py <data dir> <out dir>"""
import json, os, sys
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.lines import Line2D

DATA, OUT = sys.argv[1], sys.argv[2]
COL = {"town": "#c0392b", "hamlet": "#e67e22", "shanty": "#d35400", "settlement": "#f39c12", "port": "#8e44ad", "satellite": "#2c3e50",
       "wild": "#16a085", "break": "#f1c40f", "wreck": "#7f8c8d", "country": "#5d8aa8", "other": "#95a5a6"}
MARK = {"town": "s", "hamlet": "^", "shanty": "D", "settlement": "D", "port": "*", "wild": "o", "break": "X", "wreck": "v"}
BELT = 500
ROADC = {"Highway": "#222222", "Road": "#5a3d1e", "Track": "#a0825a", "Rail": "#6c3483"}


def kind(p, region_kind):
    r = p["role"]
    if r == "hub":
        return "town" if region_kind.get(p["region"]) == "Town" else "hamlet"
    if r in ("shanty", "port", "wild", "wreck"):
        return r
    if p["breaks"]:
        return "break"
    if "settlement" in p["tags"]:
        return "settlement"
    return "satellite" if p["serves"] >= 0 else "country" if r == "fill" else "other"


def draw(stem):
    d = json.load(open(stem + ".json"))
    r = d["raster"]; nx, nz, cell = r["nx"], r["nz"], r["cell"]
    raw = open(stem + ".bin", "rb").read()
    h = np.frombuffer(raw[: nx * nz * 4], dtype="<f4").reshape(nz, nx)
    water = np.frombuffer(raw[nx * nz * 4:], dtype=np.uint8).reshape(nz, nx) > 0
    W, H = d["widthKm"], d["heightKm"]
    gy, gx = np.gradient(h, cell)
    shade = np.clip(0.75 + (-gx * 0.7 - gy * 0.7) * 1.2, 0.2, 1.2)
    hn = (h - np.percentile(h, 2)) / max(1e-3, np.percentile(h, 98) - np.percentile(h, 2))
    base = np.clip(plt.get_cmap("gist_earth")(0.35 + 0.55 * np.clip(hn, 0, 1))[:, :, :3] * shade[:, :, None], 0, 1)
    base[water] = [0.25, 0.45, 0.75]
    fig, ax = plt.subplots(figsize=(16, 16 * H / W + 1.4), dpi=110)
    ax.imshow(base, extent=(0, W, H, 0), interpolation="bilinear")
    region_kind = {g["i"]: g["kind"] for g in d["regions"]}
    # The settlement zones as SitingTest measures them: the settlements and their satellites with the belt they work, 500 m round
    # their buildings (floorplan-refs/13-kcd-lessons.md, land belts), on dry land.
    xs, zs = (np.arange(nx) + 0.5) * cell, (np.arange(nz) + 0.5) * cell
    zone = np.zeros((nz, nx), bool)
    for p in d["places"]:
        if p["whole"] not in (-1, p["i"]) or p["siting"] == "city" or p["buried"] or p["breaks"] or kind(p, region_kind) not in ("town", "hamlet", "shanty", "settlement", "port", "satellite"):
            continue
        dx = np.maximum(0, np.maximum(p["x0"] - xs, xs - p["x1"]))
        dz = np.maximum(0, np.maximum(p["z0"] - zs, zs - p["z1"]))
        zone |= dz[:, None] ** 2 + dx[None, :] ** 2 <= BELT ** 2
    if d["city"]:
        c = d["city"]
        zone |= (zs[:, None] - c["z"]) ** 2 + (xs[None, :] - c["x"]) ** 2 <= (c["r"] + BELT) ** 2
    ax.contour(xs / 1000, zs / 1000, zone.astype(float), levels=[0.5], colors="white", linewidths=1.2)
    ax.imshow(np.where(zone & ~water, 0.0, np.nan), extent=(0, W, H, 0), cmap="Greys", vmin=0, vmax=1, alpha=0.25, interpolation="nearest")
    for g in d["regions"]:
        if g["kind"] == "Zone":
            continue
        c = {"Town": "#c0392b", "Hamlet": "#e67e22", "Port": "#8e44ad", "Industry": "#2c3e50", "Farmland": "#27ae60"}.get(g["kind"], "#999")
        ax.add_patch(plt.Circle((g["x"] / 1000, g["z"] / 1000), g["r"] / 1000, fill=False, ls="--", lw=0.6, ec=(*matplotlib.colors.to_rgb(c), 0.6)))
    for rt in d["routes"]:
        xs, zs = np.array(rt["x"]) / 1000, np.array(rt["z"]) / 1000
        cut = np.where((np.abs(np.diff(xs)) > W / 2) | (np.abs(np.diff(zs)) > H / 2))[0] + 1
        for sx, sz in zip(np.split(xs, cut), np.split(zs, cut)):
            ax.plot(sx, sz, color=ROADC.get(rt["kind"], "#000"), lw={"Highway": 2.0, "Road": 1.3, "Track": 0.8, "Rail": 1.2}.get(rt["kind"], 1),
                    ls=":" if rt["kind"] == "Rail" else "-", alpha=0.9)
    if d["ruins"]:
        ax.scatter([q["x"] / 1000 for q in d["ruins"]], [q["z"] / 1000 for q in d["ruins"]], s=10, c="#333", marker=".", alpha=0.7, zorder=3)
    for p in d["places"]:
        if p["whole"] not in (-1, p["i"]) or p["siting"] == "city" or p["buried"]:
            continue
        k = kind(p, region_kind)
        s = max(40, max(p["x1"] - p["x0"], p["z1"] - p["z0"]) / 3) * (2.5 if k == "port" else 1.8 if k == "hamlet" else 1)
        ax.scatter(p["x"] / 1000, p["z"] / 1000, s=s, c=COL[k], edgecolors="white", linewidths=0.6, marker=MARK.get(k, "o"), zorder=5)
    if d["city"]:
        c = d["city"]
        ax.add_patch(plt.Circle((c["x"] / 1000, c["z"] / 1000), c["r"] / 1000, fc="#c0392b", alpha=0.35, ec="#7b241c", lw=1.5, zorder=4))
    # The polar caps, where nothing is planned.
    for z0, z1 in ((0, d["cap"] / 1000), (H - d["cap"] / 1000, H)):
        ax.axhspan(z0, z1, fc=(0.85, 0.92, 1.0, 0.35), ec=(0.4, 0.6, 0.9, 0.9), hatch="//", lw=0.8, zorder=2)
    lx, lz = d["landing"]
    ax.scatter(lx / 1000, lz / 1000, marker="+", s=120, c="white", zorder=6)
    x0, z0 = W * 0.03, H * 0.95
    ax.plot([x0, x0 + 1], [z0, z0], color="white", lw=4, solid_capstyle="butt", zorder=7)
    ax.plot([x0, x0 + 1], [z0, z0], color="black", lw=2, solid_capstyle="butt", zorder=8)
    ax.text(x0 + 0.5, z0 - H * 0.015, "1 km", ha="center", va="bottom", fontsize=10, color="white", weight="bold", zorder=8)
    handles = [Line2D([], [], marker=MARK.get(k, "o"), ls="", color=COL[k], label=label) for k, label in
               (("town", "town hub"), ("hamlet", "hamlet hub"), ("shanty", "shanty town"), ("settlement", "settlement out in the country"), ("port", "port"),
                ("satellite", "satellite (names its seat)"), ("wild", "wild (alien, Precursor)"), ("break", "break"), ("wreck", "wreck"), ("country", "out in a zone's country"), ("other", "other"))]
    handles += [Line2D([], [], color="#555", lw=1.2, label="settlement zone (worked belt, 500 m)"), Line2D([], [], color="#333", ls="--", lw=0.6, label="plan region"),
                Line2D([], [], marker="o", ls="", ms=10, alpha=0.4, color="#c0392b", label="city (after roads)"), Line2D([], [], marker=".", ls="", color="#555", label="flavour ruin"),
                Line2D([], [], color=ROADC["Highway"], lw=2, label="highway"), Line2D([], [], color=ROADC["Road"], lw=1.3, label="road"),
                Line2D([], [], color=ROADC["Track"], lw=0.8, label="track"), Line2D([], [], color=ROADC["Rail"], ls=":", label="rail"),
                Line2D([], [], marker="+", ls="", color="k", label="landing site"), Line2D([], [], color=(0.4, 0.6, 0.9), lw=6, alpha=0.5, label="polar cap")]
    ax.legend(handles=handles, loc="upper center", bbox_to_anchor=(0.5, -0.06), ncol=7, fontsize=8, frameon=False)
    ax.set_title(f'{d["archetype"]} {d["variant"]}, {W} x {H} km, seed {d["seed"]} ({"inhabited" if d["inhabited"] else "never inhabited"})', fontsize=11)
    ax.set_xlim(0, W); ax.set_ylim(H, 0)
    ax.set_xlabel("km"); ax.set_ylabel("km")
    fig.tight_layout()
    fig.savefig(os.path.join(OUT, os.path.basename(stem) + "-map.png"))
    plt.close(fig)


os.makedirs(OUT, exist_ok=True)
for name in sorted(f for f in os.listdir(DATA) if f.endswith(".json")):
    draw(os.path.join(DATA, name[:-5]))
    print("drew", name[:-5])
