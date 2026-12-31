"""Dibuja las texturas de Panel Coop (piedra, losa, hierro, pintura roja, laton). Uso: python texturas.py carpeta
Todas se repiten sin costura. Son originales: no salen de los archivos del juego."""
import sys, zlib, struct, numpy as np
rng = np.random.default_rng(1943)
def ruido(n, base, oct=6, p=.5, estira=(1, 1)):
    out = np.zeros((n, n)); amp = 1; tot = 0
    for o in range(oct):
        fy, fx = min(n, base * 2**o * estira[0]), min(n, base * 2**o * estira[1])
        g = rng.random((fy, fx)); y = np.arange(n) * fy / n; x = np.arange(n) * fx / n
        y0, x0 = y.astype(int), x.astype(int); ty, tx = y - y0, x - x0
        ty, tx = (ty * ty * (3 - 2 * ty))[:, None], (tx * tx * (3 - 2 * tx))[None]
        a, b = g[y0][:, x0], g[y0][:, (x0 + 1) % fx]; c, d = g[(y0 + 1) % fy][:, x0], g[(y0 + 1) % fy][:, (x0 + 1) % fx]
        out += amp * ((a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty); tot += amp; amp *= p
    return out / tot
def luz(h, k):
    gx = np.roll(h, -1, 1) - np.roll(h, 1, 1); gy = np.roll(h, -1, 0) - np.roll(h, 1, 0)
    return np.clip(1 + (-gx * .7 - gy) * -k * -1, .25, 2.1)
def png(ruta, img):
    a = np.clip(img, 0, 255).astype(np.uint8); h, w, _ = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, -1)], 1).tobytes()
    ch = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    open(ruta, 'wb').write(b'\x89PNG\r\n\x1a\n' + ch(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) + ch(b'IDAT', zlib.compress(raw, 9)) + ch(b'IEND', b''))
def suave(x, a, b): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def grietas(n, base, fino): return 1 - suave(np.abs(ruido(n, base, 5, .55) - .5), 0, fino)
def tinte(v, c): return v[..., None] * np.array(c)

def muro(n=512, filas=6):
    """Sillares de castillo con junta hundida y esquinas comidas."""
    y, x = np.mgrid[0:n, 0:n].astype(float); w1, w2 = ruido(n, 6, 4) - .5, ruido(n, 6, 4) - .5
    yy, xx = (y + w1 * 13) % n, (x + w2 * 13) % n; alto = n / filas; f = (yy // alto).astype(int) % filas
    d = np.zeros((n, n)); tono = np.zeros((n, n)); dy = np.minimum(yy % alto, alto - yy % alto)
    for i in range(filas):
        cortes = np.sort((np.array([0, .27, .62]) + rng.uniform(-.05, .05, 3) + (i % 2) * .16) % 1) * n; m = f == i
        dist = np.min([np.minimum(np.abs(xx - c), n - np.abs(xx - c)) for c in cortes], 0)
        ind = np.searchsorted(cortes, xx) % 3; t = rng.uniform(.78, 1.16, 3)
        d[m] = np.minimum(dist, dy)[m]; tono[m] = t[ind][m]
    bloque = suave(d + (ruido(n, 24, 3) - .5) * 9, 1.5, 11); g = grietas(n, 4, .012) * suave(ruido(n, 3, 2), .5, .62)
    h = bloque * 5 + ruido(n, 8, 7, .62) * 5.5 - g * 2.2
    v = 62 * tono * luz(h, .42) * (.38 + .62 * bloque) * (.72 + .56 * ruido(n, 3, 5)) * (1 - .45 * g)
    img = tinte(v, (1.0, .97, .90)); musgo = suave(ruido(n, 4, 5), .56, .72) * (1 - bloque * .75)
    return img * (1 - musgo[..., None] * .45) + tinte(v * musgo * .5, (.75, .95, .55))
def losa(n=512):
    """Piedra lisa y oscura para leer encima: contraste bajo a proposito."""
    g = grietas(n, 3, .007) * suave(ruido(n, 2, 2), .48, .62)
    h = ruido(n, 6, 7, .6) * 3.2 - g * 1.6
    return tinte(33 * luz(h, .34) * (.82 + .36 * ruido(n, 3, 4)) * (1 - .4 * g), (1.0, .975, .93))
def hierro(n=256):
    h = ruido(n, 8, 6, .62) * 2.2 + ruido(n, 4, 4, .6, (8, 1)) * .8; v = 58 * luz(h, .4) * (.8 + .4 * ruido(n, 3, 4))
    o = suave(ruido(n, 4, 6, .6), .55, .72)[..., None] * .75
    return tinte(v, (.96, .98, 1.0)) * (1 - o) + tinte(v, (1.32, .82, .52)) * o
def pintura(n=256, color=(108, 25, 19), base=(1, .95, .88)):
    """Chapa pintada con saltaduras que dejan ver el metal."""
    s = suave(ruido(n, 7, 6, .62), .635, .665); r = suave(ruido(n, 4, 4, .6, (1, 10)), .735, .77) * .55; s = np.maximum(s, r)
    h = (1 - s) * 1.6 + ruido(n, 12, 5, .6) * 1.7; l = luz(h, .42)
    p = np.array(color)[None, None] * (l * (.78 + .44 * ruido(n, 3, 4)))[..., None]
    return p * (1 - s[..., None]) + tinte(60 * l, base) * s[..., None]
if __name__ == '__main__':
    for nombre, f in dict(muro=muro, losa=losa, hierro=hierro, rojo=pintura, laton=lambda: pintura(color=(168, 130, 66), base=(1.15, .9, .62))).items():
        png(f'{sys.argv[1]}/{nombre}.png', f())
