# 生成飞剑素材：五色细长剑，剑尖朝上，再按顺时针 32 个方向收进 FlyingSword.Lib。
# 剑身大约一字高，光晕收在刃边，拖尾很短。运行：python3 Tools/FlySword/make_sprites.py
from PIL import Image
import math, os, struct, gzip

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PNG_DIR = os.path.join(ROOT, "Client", "Data", "FlyingSword")
LIB_PATH = os.path.join(ROOT, "Client", "Data", "FlyingSword.Lib")
SIZE = 128
SUP = 4
DIRS = 32
# 青白、绿、黄、橙、橙红
COLORS = [(150, 236, 255), (55, 220, 80), (255, 214, 40), (255, 132, 24), (255, 54, 32)]


def clamp(v):
    return 0 if v < 0 else 255 if v > 255 else int(v)


def dist_seg(px, py, ax, ay, bx, by):
    abx, aby = bx - ax, by - ay
    l2 = abx * abx + aby * aby
    if l2 < 1e-8:
        return math.hypot(px - ax, py - ay), 0.0
    t = ((px - ax) * abx + (py - ay) * aby) / l2
    t = 0.0 if t < 0 else 1.0 if t > 1 else t
    qx, qy = ax + abx * t, ay + aby * t
    return math.hypot(px - qx, py - qy), t


def draw_master(rgb, n):
    """画在 n×n 上，坐标系按最终 128 像素。剑尖朝上，剑身中心在画布中心。"""
    scale = n / SIZE
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    px = img.load()
    cr, cg, cb = rgb
    tip_y, base_y = -24.0, 12.0
    guard_y = 13.2
    grip0, grip1 = 15.0, 23.5
    pom_y = 26.0
    tail0, tail1 = 28.0, 40.0

    def hw(t):
        return 0.32 + 2.15 * (t ** 0.78)

    for y in range(n):
        for x in range(n):
            dx = (x + 0.5) / scale - SIZE / 2
            dy = (y + 0.5) / scale - SIZE / 2
            R = G = B = A = 0.0

            def under(rr, gg, bb, aa):
                nonlocal R, G, B, A
                if aa <= 0:
                    return
                inv = 1 - min(1, A / 255)
                R += rr * inv
                G += gg * inv
                B += bb * inv
                A += aa * inv

            def over(rr, gg, bb, aa):
                nonlocal R, G, B, A
                if aa <= 0:
                    return
                k = min(1, aa / 255)
                R = R * (1 - k) + rr * k
                G = G * (1 - k) + gg * k
                B = B * (1 - k) + bb * k
                A = A * (1 - k) + 255 * k

            td, tt = dist_seg(dx, dy, 0, tail0, 0, tail1)
            thw = 1.35 * (1 - tt) ** 0.55
            if td < thw + 2.6:
                fade = (1 - tt) ** 1.2
                core = math.exp(-((td / max(0.3, thw)) ** 2))
                glow = math.exp(-((td / 1.55) ** 2))
                ta = (core * 0.8 + glow * 0.4) * fade
                under(cr, cg, cb, ta * 190)

            bd, bt = dist_seg(dx, dy, 0, tip_y, 0, base_y)
            w = hw(bt)
            if 0 <= bt <= 1 and bd < w + 4.8:
                gd = bd - w
                if gd < 4.2:
                    ga = math.exp(-((max(0, gd) / 1.25) ** 2)) * 0.8
                    under(cr, cg, cb, ga * 190)
                if bd <= w + 0.8:
                    edge = max(0, min(1, (w + 0.8 - bd) / 1.1))
                    ridge = math.exp(-((bd / 0.58) ** 2))
                    mr = cr * (1 - ridge) + 255 * ridge
                    mg = cg * (1 - ridge) + 255 * ridge
                    mb = cb * (1 - ridge) + 255 * ridge
                    if bd > w - 0.4:
                        sh = max(0, min(1, (bd - (w - 0.4)) / 1.15))
                        mr *= 1 - 0.55 * sh
                        mg *= 1 - 0.55 * sh
                        mb *= 1 - 0.55 * sh
                    over(mr, mg, mb, 255 * edge)

            if abs(dy - guard_y) < 1.25 and abs(dx) < 6.4:
                nx = abs(dx) / 6.4
                ny = abs(dy - guard_y) / 1.25
                e = nx * nx + ny * ny
                if e <= 1:
                    rim = e
                    over(230 * (1 - rim * 0.25) + cr * 0.22,
                         224 * (1 - rim * 0.25) + cg * 0.22,
                         210 * (1 - rim * 0.25) + cb * 0.16, 255)

            if grip0 <= dy <= grip1 and abs(dx) < 1.45:
                wrap = 0.7 + 0.3 * (0.5 + 0.5 * math.sin((dy - grip0) * 2.4))
                over((26 + cr * 0.2) * wrap, (20 + cg * 0.16) * wrap, (16 + cb * 0.12) * wrap, 255)

            pd = math.hypot(dx, dy - pom_y)
            if pd < 2.35:
                k = 1 - pd / 2.35
                over(150 * k + cr * 0.5 + 24, 140 * k + cg * 0.5 + 20, 130 * k + cb * 0.4 + 16, 255)
            elif pd < 3.6:
                under(cr, cg, cb, math.exp(-((pd - 2.35) / 0.85) ** 2) * 60)

            sd = math.hypot(dx, dy - tip_y)
            if sd < 2.4:
                sa = math.exp(-(sd / 0.9) ** 2)
                over(255, 255, 255, 255 * sa)

            if A > 1:
                px[x, y] = (clamp(R), clamp(G), clamp(B), clamp(A))
    return img


def gzip_bgra(im):
    raw = im.convert("RGBA").tobytes()
    bgra = bytearray(len(raw))
    for i in range(0, len(raw), 4):
        r, g, b, a = raw[i:i + 4]
        bgra[i] = b
        bgra[i + 1] = g
        bgra[i + 2] = r
        bgra[i + 3] = a
    return gzip.compress(bytes(bgra), compresslevel=9, mtime=0)


def save_lib(images):
    payloads = []
    for im in images:
        blob = gzip_bgra(im)
        # width, height, x, y, shadowX, shadowY, shadow, length, bytes
        # x,y = -64 让引擎用偏移绘制时，落点就是剑身中心
        payloads.append(struct.pack("<hhhhhhBi", SIZE, SIZE, -SIZE // 2, -SIZE // 2, 0, 0, 0, len(blob)) + blob)

    count = len(payloads)
    header = 12 + count * 4
    indices = []
    cursor = header
    blob = b"".join(payloads)
    for part in payloads:
        indices.append(cursor)
        cursor += len(part)
    frame_seek = header + len(blob)
    out = struct.pack("<iii", 3, count, frame_seek)
    out += struct.pack("<" + "i" * count, *indices)
    out += blob
    out += struct.pack("<i", 0)  # 没有动作帧表
    os.makedirs(os.path.dirname(LIB_PATH), exist_ok=True)
    with open(LIB_PATH, "wb") as f:
        f.write(out)
    return len(out)


def main():
    os.makedirs(PNG_DIR, exist_ok=True)
    frames = []
    for ci, col in enumerate(COLORS):
        master = draw_master(col, SIZE * SUP)
        upright = master.resize((SIZE, SIZE), Image.Resampling.LANCZOS)
        upright.save(os.path.join(PNG_DIR, f"{ci}.png"))
        for d in range(DIRS):
            # PIL 正角度是逆时针；游戏里方向 0 朝上，序号增加为顺时针
            deg = -d * (360.0 / DIRS)
            rot = master.rotate(deg, resample=Image.Resampling.BICUBIC, expand=False)
            frames.append(rot.resize((SIZE, SIZE), Image.Resampling.LANCZOS))
        bb = upright.getchannel("A").point(lambda p: 255 if p > 18 else 0).getbbox()
        print(f"colour {ci} bbox {bb}")
    nbytes = save_lib(frames)
    print(f"lib {LIB_PATH} images={len(frames)} bytes={nbytes}")


if __name__ == "__main__":
    main()
