import math, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

S = 1024  # supersample; final 512
C = S / 2
FONT = "/mnt/user-data/uploads/Games/sci-fi-game/Assets/ThirdParty/Fonts/Orbitron/Orbitron-Black.ttf"

TIERS = {
    1: dict(name="bronze", base=(178, 112, 62), light=(246, 196, 140), dark=(84, 46, 22)),
    2: dict(name="prata", base=(176, 184, 196), light=(252, 253, 255), dark=(82, 88, 100)),
    3: dict(name="ouro", base=(222, 170, 48), light=(255, 238, 150), dark=(118, 76, 8)),
    4: dict(name="platina", base=(150, 204, 224), light=(238, 252, 255), dark=(52, 88, 112)),
    5: dict(name="diamante", base=(130, 220, 255), light=(248, 255, 255), dark=(70, 60, 170)),
}


def yy_xx():
    y, x = np.mgrid[0:S, 0:S].astype(np.float32)
    return y, x


Y, X = yy_xx()
DX, DY = X - C, Y - C
R = np.sqrt(DX ** 2 + DY ** 2)
ANG = np.arctan2(DY, DX)


def metal(t, base, light, dark):
    """Gradiente metálico: luz em cima à esquerda, escuro embaixo à direita, com faixa de brilho."""
    shade = (-(DX + DY) / (S * 0.7))  # -1..1
    shade = np.clip(shade * 0.9 + 0.15 * np.sin(ANG * 3 + t), -1, 1)
    out = np.zeros((S, S, 3), np.float32)
    b, l, d = np.array(base, np.float32), np.array(light, np.float32), np.array(dark, np.float32)
    pos = np.clip(shade, 0, 1)[..., None]
    neg = np.clip(-shade, 0, 1)[..., None]
    out = b + (l - b) * pos - (b - d) * neg
    return np.clip(out, 0, 255)


def to_img(rgb, mask):
    a = (np.clip(mask, 0, 1) * 255).astype(np.uint8)
    img = Image.fromarray(np.dstack([rgb.astype(np.uint8), a]), "RGBA")
    return img


def smooth_mask(cond, soft=1.5):
    return np.clip(cond / soft + 0.5, 0, 1)


def spikes(n, r_in, r_out, rot=0.0, sharp=1.0):
    """Estrela de n pontas: raio varia com o ângulo."""
    a = (ANG + rot) * n / 2
    tri = np.abs((a / math.pi) % 1 * 2 - 1)  # 0..1 dente de serra
    radius = r_in + (r_out - r_in) * (1 - tri) ** sharp
    return smooth_mask(radius - R, 2.0)


def ring(r_in, r_out):
    return smooth_mask(np.minimum(R - r_in, r_out - R), 1.5)


def disc(r):
    return smooth_mask(r - R, 1.5)


def compose(layers):
    canvas = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    for img in layers:
        canvas = Image.alpha_composite(canvas, img)
    return canvas


def skull(draw_scale=1.0, eye=(255, 40, 30), tier=1):
    """Crânio de robô original (cromado, olhos vermelhos, mandíbula de grade)."""
    W = S
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    cx, cy = W / 2, W / 2 - 20
    s = 1.0 * draw_scale

    def P(x, y):
        return (cx + x * s, cy + y * s)

    steel_hi, steel, steel_lo = (232, 238, 246), (150, 160, 175), (58, 64, 78)
    outline = (18, 20, 28)
    # Cranio (cúpula) + têmporas
    d.ellipse([P(-150, -205), P(150, 95)], fill=steel, outline=outline, width=10)
    d.polygon([P(-150, -40), P(-118, 115), P(118, 115), P(150, -40)], fill=steel, outline=outline)
    # Brilho da cúpula
    d.ellipse([P(-110, -185), P(30, -70)], fill=steel_hi)
    d.ellipse([P(-80, -170), P(0, -110)], fill=(250, 252, 255))
    # Sulco central e placas
    d.line([P(0, -200), P(0, -70)], fill=steel_lo, width=8)
    d.line([P(-150, -60), P(-95, -50)], fill=steel_lo, width=7)
    d.line([P(150, -60), P(95, -50)], fill=steel_lo, width=7)
    # Parafusos das têmporas
    for sx in (-128, 128):
        d.ellipse([P(sx - 16, 0), P(sx + 16, 32)], fill=steel_lo, outline=outline, width=5)
        d.ellipse([P(sx - 6, 10), P(sx + 6, 22)], fill=steel_hi)
    # Testa (placa da sobrancelha)
    d.polygon([P(-128, -42), P(-20, -26), P(0, -14), P(20, -26), P(128, -42), P(118, -2), P(-118, -2)],
              fill=steel_lo, outline=outline)
    # Órbitas (olhos fundos)
    for sx in (-1, 1):
        d.polygon([P(sx * 18, -4), P(sx * 112, -8), P(sx * 104, 52), P(sx * 30, 56)], fill=(14, 14, 20), outline=outline)
    # Nariz
    d.polygon([P(-20, 66), P(20, 66), P(10, 98), P(-10, 98)], fill=(14, 14, 20))
    # Maçãs (placas) e mandíbula
    d.polygon([P(-122, 70), P(-40, 92), P(-46, 132), P(-108, 140)], fill=steel, outline=outline)
    d.polygon([P(122, 70), P(40, 92), P(46, 132), P(108, 140)], fill=steel, outline=outline)
    d.rounded_rectangle([P(-92, 118), P(92, 212)], radius=26 * s, fill=steel_lo, outline=outline, width=8)
    # Dentes (grade)
    for i in range(-4, 5):
        x = i * 18
        d.rounded_rectangle([P(x - 7, 128), P(x + 7, 166)], radius=4, fill=steel_hi)
        d.rounded_rectangle([P(x - 7, 168), P(x + 7, 200)], radius=4, fill=steel)
    d.line([P(-88, 167), P(88, 167)], fill=outline, width=6)
    # Pistões do queixo
    for sx in (-1, 1):
        d.line([P(sx * 104, 92), P(sx * 96, 170)], fill=steel_hi, width=10)

    # Olhos que brilham (vermelho): núcleo + halo
    glow = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    g = ImageDraw.Draw(glow)
    for sx in (-1, 1):
        ex, ey = sx * 64, 26
        g.ellipse([P(ex - 44, ey - 34), P(ex + 44, ey + 34)], fill=eye + (200,))
    glow = glow.filter(ImageFilter.GaussianBlur(26))
    img = Image.alpha_composite(img, glow)
    d = ImageDraw.Draw(img)
    for sx in (-1, 1):
        ex, ey = sx * 64, 26
        d.ellipse([P(ex - 22, ey - 16), P(ex + 22, ey + 16)], fill=eye)
        d.ellipse([P(ex - 10, ey - 7), P(ex + 10, ey + 7)], fill=(255, 220, 200))
    return img


def medal(tier):
    t = TIERS[tier]
    base, light, dark = t["base"], t["light"], t["dark"]
    layers = []
    # Brilho de fundo (aura)
    aura = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ad = ImageDraw.Draw(aura)
    ad.ellipse([C - 470, C - 470, C + 470, C + 470], fill=light + (90,))
    aura = aura.filter(ImageFilter.GaussianBlur(40))
    layers.append(aura)
    # Estrela de pontas (atrás), mais pontas e maior nos níveis altos
    n = [8, 10, 12, 14, 16][tier - 1]
    layers.append(to_img(metal(0.3, dark, base, (20, 20, 24)), spikes(n, 330, 470 + tier * 6, rot=math.pi / n, sharp=1.3)))
    layers.append(to_img(metal(0.0, base, light, dark), spikes(n, 300, 420 + tier * 5, sharp=1.6)))
    # Anel externo metálico com chanfro
    layers.append(to_img(metal(1.0, base, light, dark), ring(300, 380)))
    layers.append(to_img(np.full((S, S, 3), (20, 22, 30), np.float32), ring(372, 380)))
    layers.append(to_img(metal(2.0, light, (255, 255, 255), base), ring(300, 312)))
    # Marcas no anel (rebites tecnológicos)
    notches = np.zeros((S, S), np.float32)
    for k in range(24):
        a = k * math.tau / 24
        px, py = C + math.cos(a) * 342, C + math.sin(a) * 342
        notches = np.maximum(notches, smooth_mask(9 - np.sqrt((X - px) ** 2 + (Y - py) ** 2), 1.5))
    layers.append(to_img(metal(0.5, dark, base, (10, 10, 14)), notches))
    # Disco de dentro (escuro, com brilho da cor do nível)
    inner_rgb = np.zeros((S, S, 3), np.float32)
    glow = np.clip(1 - R / 300, 0, 1)[..., None]
    inner_rgb[:] = np.array((10, 14, 26), np.float32)
    inner_rgb = inner_rgb + glow * np.array(base, np.float32) * 0.35
    layers.append(to_img(inner_rgb, disc(300)))
    # Linhas de circuito no disco
    circ = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    cd = ImageDraw.Draw(circ)
    col = light + (70,)
    for k in range(8):
        a = k * math.tau / 8 + 0.2
        x1, y1 = C + math.cos(a) * 140, C + math.sin(a) * 140
        x2, y2 = C + math.cos(a) * 270, C + math.sin(a) * 270
        cd.line([x1, y1, x2, y2], fill=col, width=5)
        cd.ellipse([x2 - 10, y2 - 10, x2 + 10, y2 + 10], outline=col, width=5)
    cd.ellipse([C - 250, C - 250, C + 250, C + 250], outline=light + (50,), width=4)
    layers.append(circ)
    # Crânio de robô
    layers.append(skull(1.08, tier=tier))
    # Diamante: brilho facetado por cima
    if tier == 5:
        fac = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        fd = ImageDraw.Draw(fac)
        for k in range(n):
            a1 = k * math.tau / n
            a2 = (k + 0.5) * math.tau / n
            fd.polygon([(C + math.cos(a1) * 310, C + math.sin(a1) * 310), (C + math.cos(a2) * 470, C + math.sin(a2) * 470),
                        (C + math.cos(a1 + math.tau / n) * 310, C + math.sin(a1 + math.tau / n) * 310)],
                       fill=(255, 255, 255, 40 if k % 2 else 0))
        layers.append(fac)
    # Placa com o número do abate (fonte robótica)
    plate = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pd = ImageDraw.Draw(plate)
    pw, ph, py = 230, 120, C + 300
    pd.polygon([(C - pw, py - ph / 2), (C + pw, py - ph / 2), (C + pw - 40, py + ph / 2), (C - pw + 40, py + ph / 2)],
               fill=(14, 16, 24, 255), outline=light + (255,), width=10)
    font = ImageFont.truetype(FONT, 120)
    text = f"{tier}"
    bbox = pd.textbbox((0, 0), text, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    tx, ty = C - tw / 2 - bbox[0], py - th / 2 - bbox[1]
    # número em degradê metálico
    num_mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(num_mask).text((tx, ty), text, font=font, fill=255)
    num_rgb = Image.new("RGB", (S, S), light)
    num = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    num.paste(num_rgb, (0, 0), num_mask)
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((tx, ty), text, font=font, fill=base + (255,), stroke_width=10, stroke_fill=base + (255,))
    shadow = shadow.filter(ImageFilter.GaussianBlur(6))
    layers += [plate, shadow, num]

    out = compose(layers)
    return out.resize((512, 512), Image.LANCZOS)


if __name__ == "__main__":
    for tier in range(1, 6):
        img = medal(tier)
        img.save(f"killmark_{tier}.png")
    # folha de prévia
    sheet = Image.new("RGBA", (512 * 5, 512), (20, 24, 36, 255))
    for tier in range(1, 6):
        sheet.alpha_composite(Image.open(f"killmark_{tier}.png"), (512 * (tier - 1), 0))
    sheet.convert("RGB").resize((1280, 256)).save("previa.png")
    print("ok")
