"""Menggambar kebun bambu untuk halaman web: docs/img/grove-day.svg dan grove-night.svg."""
import math, random, pathlib
OUT = pathlib.Path(__file__).parents[1] / 'img'
DAY = [('#c3dd98', '#d3e8ae', '#b5d389'), ('#8fc063', '#a9d47c', '#77aa4e'), ('#4d9142', '#6fb055', '#377534')]
NIGHT = [('#1d4a4b', '#235556', '#19403f'), ('#17403f', '#1d4a49', '#123534'), ('#0e2e2e', '#143a39', '#0a2525')]

def stalk(r, x, w, lean, c):
    base, light, shade = c; o = []; y = 940; k = 0
    while y > -80:
        h = w * r.uniform(4.2, 5.2); a = x + lean * (940 - y); b = x + lean * (940 - y + h); t = w / 2; n = t * .86
        o.append(f'<path fill="{base}" d="M{a-t:.0f} {y:.0f}Q{(a+b)/2-n:.0f} {y-h/2:.0f} {b-t:.0f} {y-h+4:.0f}H{b+t:.0f}Q{(a+b)/2+n:.0f} {y-h/2:.0f} {a+t:.0f} {y:.0f}Z"/>')
        o.append(f'<path fill="{shade}" d="M{a+t*.35:.0f} {y:.0f}Q{(a+b)/2+n*.3:.0f} {y-h/2:.0f} {b+t*.35:.0f} {y-h+4:.0f}H{b+t:.0f}Q{(a+b)/2+n:.0f} {y-h/2:.0f} {a+t:.0f} {y:.0f}Z"/>')
        o.append(f'<path stroke="{light}" stroke-width="{w*.13:.1f}" stroke-linecap="round" d="M{a-t*.5:.0f} {y-h*.16:.0f}L{(a*.3+b*.7)-t*.5:.0f} {y-h*.7:.0f}"/>')
        o.append(f'<rect fill="{shade}" x="{b-t*1.12:.0f}" y="{y-h:.0f}" width="{w*1.12:.0f}" height="{w*.17:.0f}" rx="{w*.08:.0f}"/>')
        if k and r.random() < .5: o.append(leaves(r, b + t * r.choice((-1, 1)), y - h, w, c))
        y -= h; k += 1
    return ''.join(o)

def leaf(x, y, l, a, f):
    p = lambda u, v: f'{x+u*math.cos(a)-v*math.sin(a):.0f} {y+u*math.sin(a)+v*math.cos(a):.0f}'
    return f'<path fill="{f}" d="M{p(0,0)}Q{p(l*.35,-l*.17)} {p(l,0)}Q{p(l*.35,l*.13)} {p(0,0)}Z"/>'

def leaves(r, x, y, w, c):
    s = r.choice((0, math.pi)); return ''.join(leaf(x, y, w * r.uniform(2.6, 4), s + (1 if s == 0 else -1) * d + r.uniform(-.12, .12), r.choice(c[:2])) for d in (.15, .6, 1.05))

def grove(name, pal, seed):
    r = random.Random(seed); o = []
    for c, n, lo, hi, a, b in ((pal[0], 5, 20, 28, 60, 560), (pal[1], 4, 34, 44, 20, 400), (pal[2], 3, 58, 72, 5, 215)):
        step = (b - a) / n
        for i in range(n): o.append(stalk(r, a + step * (i + r.uniform(.15, .85)), r.uniform(lo, hi), r.uniform(-.03, .05), c))
    # Rumpun daun di sudut atas membingkai langit.
    for i in range(16): o.append(leaf(r.uniform(-30, 330) , r.uniform(-30, 60), r.uniform(130, 230), r.uniform(.35, 1.35), r.choice(pal[2])))
    (OUT / name).write_text(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 640 940" fill="none">{"".join(o)}</svg>', encoding='utf-8')
grove('grove-day.svg', DAY, 11); grove('grove-night.svg', NIGHT, 11)
