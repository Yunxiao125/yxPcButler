#!/usr/bin/env python3
"""
Generate ultra-luxury yxPcButler v1.1.0 logo, PWA icons, and multi-size Windows .ico.
- Palette: Microsoft PC Manager Blue-Green / Cyan-Emerald (#0078D4 -> #009EB0 -> #00BFA5)
- Watermark: lower-center ("下居中上") engraved "yx" with sterling-silver outer rim/halo
  and deep obsidian black inner core ("白银内黑芯颜色").
"""
import math
import os
import random
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILD = os.path.join(ROOT, "build")
BASE_PATH = os.path.join(BUILD, "logo_base.png")
FONT_PATH = os.path.join(BUILD, "fonts", "hp-en.ttf")

SIZE = 2048  # 4x supersampling for razor-sharp anti-aliasing


def make_squircle_mask(size, radius_ratio=0.22):
    mask = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(mask)
    r = int(size * radius_ratio)
    draw.rounded_rectangle([0, 0, size - 1, size - 1], radius=r, fill=255)
    return mask


def generate_procedural_base(size):
    """
    Luxury Microsoft PC Manager Blue-Green / Cyan-Emerald titanium shield crest.
    Rendered at 2048x2048 with radial brushed ocean-teal canvas, precision chronograph
    dial rings, beveled azure-emerald shield, faceted aqua crystal core, and clean
    lower-center plate for the engraved 'yx' silver-rim black-core watermark.
    """
    rng = random.Random(2026)
    cx = size / 2.0
    cy = size / 2.0

    # 1. Deep ocean-teal -> bright cyan-slate radial metallic canvas
    img = Image.new("RGBA", (size, size), (4, 34, 44, 255))
    bdraw = ImageDraw.Draw(img)
    for step in range(120, 0, -1):
        t = step / 120.0
        rad = size * 0.78 * t
        c_r = int(20 * ((1 - t) ** 1.4) + 3 * t)
        c_g = int(124 * ((1 - t) ** 1.3) + 28 * t)
        c_b = int(146 * ((1 - t) ** 1.25) + 42 * t)
        bdraw.ellipse([cx - rad, cy - size * 0.12 - rad, cx + rad, cy - size * 0.12 + rad],
                      fill=(c_r, c_g, c_b, 255))

    # Subtle diagonal brushed metallic sheen lines
    brushed = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    brdraw = ImageDraw.Draw(brushed)
    for i in range(-size, size * 2, 7):
        a = rng.randint(4, 15)
        brdraw.line([(i, 0), (i - size * 0.45, size)], fill=(140, 238, 240, a), width=2)
    img = Image.alpha_composite(img, brushed)

    # Top ambient aqua-blue softbox reflection
    softbox = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sbdraw = ImageDraw.Draw(softbox)
    sbdraw.ellipse([size * 0.06, -size * 0.25, size * 0.94, size * 0.44], fill=(92, 236, 224, 52))
    softbox = softbox.filter(ImageFilter.GaussianBlur(95))
    img = Image.alpha_composite(img, softbox)

    # 2. Concentric precision watchmaker dial rings
    dial_cy = size * 0.44
    dial = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dial)
    for ratio, alpha, w in [(0.455, 58, 3), (0.435, 130, 4), (0.422, 48, 2), (0.375, 76, 2), (0.315, 48, 2)]:
        rad = size * ratio
        dd.ellipse([cx - rad, dial_cy - rad, cx + rad, dial_cy + rad],
                   outline=(168, 242, 242, alpha), width=w)
    for i in range(72):
        ang = math.radians(i * 5)
        r_out = size * 0.433
        is_major = (i % 6 == 0)
        r_in = size * (0.404 if is_major else (0.415 if i % 3 == 0 else 0.422))
        x1 = cx + math.cos(ang) * r_in
        y1 = dial_cy + math.sin(ang) * r_in
        x2 = cx + math.cos(ang) * r_out
        y2 = dial_cy + math.sin(ang) * r_out
        dd.line([x1, y1, x2, y2],
                fill=(218, 250, 248, 185 if is_major else 72),
                width=5 if is_major else 2)
    img = Image.alpha_composite(img, dial)

    # 3. Sculpted outer luxury shield (elevated cleanly above lower-center 'yx')
    shield_outer = [
        (cx, size * 0.088),
        (size * 0.79, size * 0.188),
        (size * 0.768, size * 0.468),
        (size * 0.695, size * 0.618),
        (cx, size * 0.708),
        (size * 0.305, size * 0.618),
        (size * 0.232, size * 0.468),
        (size * 0.21, size * 0.188),
    ]
    shield_mid = [
        (cx, size * 0.118),
        (size * 0.758, size * 0.210),
        (size * 0.738, size * 0.460),
        (size * 0.670, size * 0.598),
        (cx, size * 0.680),
        (size * 0.330, size * 0.598),
        (size * 0.262, size * 0.460),
        (size * 0.242, size * 0.210),
    ]
    shield_inner = [
        (cx, size * 0.145),
        (size * 0.728, size * 0.232),
        (size * 0.710, size * 0.452),
        (size * 0.648, size * 0.578),
        (cx, size * 0.652),
        (size * 0.352, size * 0.578),
        (size * 0.290, size * 0.452),
        (size * 0.272, size * 0.232),
    ]

    # Ambient shield drop shadow
    sh = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(sh).polygon([(p[0], p[1] + 24) for p in shield_outer], fill=(0, 14, 22, 210))
    sh = sh.filter(ImageFilter.GaussianBlur(48))
    img = Image.alpha_composite(img, sh)

    # Outer Microsoft PC Manager blue-green metallic shield gradient (#46F0D6 -> #00B4A4 -> #0078D4)
    outer_mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(outer_mask).polygon(shield_outer, fill=255)
    plat_grad = Image.new("RGBA", (size, size), (0, 0, 0, 255))
    pgd = ImageDraw.Draw(plat_grad)
    y0 = int(size * 0.08)
    y1 = int(size * 0.72)
    for y in range(y0, y1):
        t = (y - y0) / float(y1 - y0)
        if t < 0.42:
            u = t / 0.42
            # Top mint-aqua highlight -> crisp Microsoft teal
            col = (int(134 - 134 * u), int(246 - 58 * u), int(230 - 38 * u), 255)
        elif t < 0.78:
            u = (t - 0.42) / 0.36
            # Teal -> rich Fluent azure-cyan
            col = (0, int(188 - 54 * u), int(192 + 12 * u), 255)
        else:
            u = (t - 0.78) / 0.22
            # Azure-cyan -> deep luminous ocean teal
            col = (int(12 + 34 * u), int(134 + 54 * u), int(204 + 18 * u), 255)
        pgd.line([0, y, size, y], fill=col)
    shield_layer = Image.composite(plat_grad, Image.new("RGBA", (size, size), (0, 0, 0, 0)), outer_mask)
    img = Image.alpha_composite(img, shield_layer)

    # Mid deep cyan-teal chamfer frame
    mid_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(mid_layer).polygon(shield_mid, fill=(8, 44, 56, 255))
    img = Image.alpha_composite(img, mid_layer)

    # Inner deep jewel-teal faceted vault (subtle left/right two-tone lighting)
    in_left = [shield_inner[0], (cx, size * 0.652), shield_inner[5], shield_inner[6], shield_inner[7]]
    in_right = [shield_inner[0], shield_inner[1], shield_inner[2], shield_inner[3], (cx, size * 0.652)]
    vault = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    vd = ImageDraw.Draw(vault)
    vd.polygon(in_left, fill=(6, 48, 60, 255))
    vd.polygon(in_right, fill=(4, 32, 44, 255))
    vd.line(shield_inner + [shield_inner[0]], fill=(108, 232, 224, 175), width=5)
    img = Image.alpha_composite(img, vault)

    # Vertical specular center ridge inside shield
    ridge = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(ridge).line([(cx, size * 0.145), (cx, size * 0.652)], fill=(158, 248, 244, 65), width=4)
    img = Image.alpha_composite(img, ridge)

    # 4. Faceted Blue-Green Guardian Crystal Core
    core_cy = size * 0.39
    orbit = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    od = ImageDraw.Draw(orbit)
    orad = size * 0.178
    od.ellipse([cx - orad, core_cy - orad, cx + orad, core_cy + orad], outline=(112, 236, 228, 92), width=4)
    od.arc([cx - orad, core_cy - orad, cx + orad, core_cy + orad], start=-50, end=45, fill=(176, 255, 244, 240), width=8)
    od.arc([cx - orad, core_cy - orad, cx + orad, core_cy + orad], start=130, end=225, fill=(64, 212, 228, 225), width=8)
    img = Image.alpha_composite(img, orbit)

    d_top = (cx, core_cy - size * 0.155)
    d_r = (cx + size * 0.132, core_cy)
    d_bot = (cx, core_cy + size * 0.155)
    d_l = (cx - size * 0.132, core_cy)
    d_mid = (cx, core_cy)

    # Luminous emerald-cyan glow behind diamond core
    cglow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(cglow).polygon([d_top, d_r, d_bot, d_l], fill=(42, 232, 216, 170))
    cglow = cglow.filter(ImageFilter.GaussianBlur(44))
    img = Image.alpha_composite(img, cglow)

    crystal = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    cd = ImageDraw.Draw(crystal)
    # 4 crisp blue-green metallic facets
    cd.polygon([d_top, d_r, d_mid], fill=(166, 255, 244, 255))   # top-right mint aqua
    cd.polygon([d_top, d_mid, d_l], fill=(56, 214, 206, 255))    # top-left bright teal
    cd.polygon([d_mid, d_r, d_bot], fill=(0, 114, 178, 255))     # bottom-right fluent blue
    cd.polygon([d_l, d_mid, d_bot], fill=(0, 158, 170, 255))     # bottom-left cyan-emerald
    # Inner deep teal-obsidian jewel
    ir = size * 0.068
    cd.polygon([(cx, core_cy - ir), (cx + ir, core_cy), (cx, core_cy + ir), (cx - ir, core_cy)],
               fill=(4, 26, 36, 255), outline=(204, 255, 248, 245))
    cd.line([(cx, core_cy - ir), (cx + ir, core_cy), (cx, core_cy + ir), (cx - ir, core_cy), (cx, core_cy - ir)],
            fill=(204, 255, 248, 245), width=6)
    cd.ellipse([cx - 14, core_cy - 14, cx + 14, core_cy + 14], fill=(235, 255, 252, 255))
    cd.line([d_top, d_r, d_bot, d_l, d_top], fill=(224, 255, 252, 255), width=6)
    img = Image.alpha_composite(img, crystal)

    # Subtle winged aqua chevrons flanking the shield top corners
    wings = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    wd = ImageDraw.Draw(wings)
    for sign in (-1, 1):
        wd.line([(cx + sign * size * 0.145, size * 0.215), (cx + sign * size * 0.215, size * 0.252)],
                fill=(152, 248, 238, 185), width=6)
        wd.line([(cx + sign * size * 0.162, size * 0.250), (cx + sign * size * 0.215, size * 0.278)],
                fill=(78, 210, 218, 125), width=4)
    img = Image.alpha_composite(img, wings)

    # Star glint at apex of shield
    glint = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glint)
    gx, gy = cx, size * 0.088
    gd.line([(gx - 68, gy), (gx + 68, gy)], fill=(232, 255, 252, 235), width=5)
    gd.line([(gx, gy - 44), (gx, gy + 44)], fill=(232, 255, 252, 235), width=5)
    gd.ellipse([gx - 18, gy - 18, gx + 18, gy + 18], fill=(255, 255, 255, 250))
    glint = glint.filter(ImageFilter.GaussianBlur(7))
    img = Image.alpha_composite(img, glint)

    # Subtle dark grounding gradient behind lower-center 'yx' watermark so silver rim pops
    foot = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    fd = ImageDraw.Draw(foot)
    for y in range(int(size * 0.68), size):
        t = (y - size * 0.68) / (size * 0.32)
        fd.line([0, y, size, y], fill=(2, 16, 22, int(135 * t)))
    img = Image.alpha_composite(img, foot)

    # Thin sterling-silver hairline bracket framing the lower-center watermark area
    acc = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ad = ImageDraw.Draw(acc)
    by = size * 0.822
    ad.line([(size * 0.21, by), (size * 0.34, by)], fill=(198, 240, 242, 160), width=4)
    ad.line([(size * 0.66, by), (size * 0.79, by)], fill=(198, 240, 242, 160), width=4)
    ad.ellipse([size * 0.201, by - 7, size * 0.215, by + 7], fill=(234, 252, 252, 220))
    ad.ellipse([size * 0.785, by - 7, size * 0.799, by + 7], fill=(234, 252, 252, 220))
    img = Image.alpha_composite(img, acc)

    return img


def load_base_image(size):
    print("Generating Microsoft PC Manager blue-green luxury shield base.")
    return generate_procedural_base(size)


def draw_metallic_bevel_rim(img, mask):
    size = img.size[0]
    overlay = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    r = int(size * 0.22)
    draw.rounded_rectangle([14, 14, size - 15, size - 15], radius=int(r * 0.96),
                           outline=(180, 244, 242, 185), width=10)
    draw.rounded_rectangle([26, 26, size - 27, size - 27], radius=int(r * 0.94),
                           outline=(4, 34, 44, 165), width=6)

    gleam = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    gdraw = ImageDraw.Draw(gleam)
    gdraw.rounded_rectangle([16, 16, size - 17, size - 17], radius=int(r * 0.96),
                            outline=(240, 255, 254, 210), width=8)
    gmask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(gmask).rectangle([int(size * 0.16), 0, int(size * 0.84), int(size * 0.08)], fill=210)
    gmask = gmask.filter(ImageFilter.GaussianBlur(42))
    gleam.putalpha(ImageChops.multiply(gleam.split()[3], gmask))
    overlay = Image.alpha_composite(overlay, gleam)

    alpha = ImageChops.multiply(overlay.split()[3], mask)
    overlay.putalpha(alpha)
    return Image.alpha_composite(img, overlay)


def load_watermark_font(font_size):
    candidates = [
        FONT_PATH,
        r"C:\Windows\Fonts\georgiaz.ttf",
        r"C:\Windows\Fonts\georgiab.ttf",
        r"C:\Windows\Fonts\timesbd.ttf",
        r"C:\Windows\Fonts\segoeuib.ttf",
    ]
    for p in candidates:
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, font_size)
            except Exception:
                continue
    return ImageFont.load_default()


def engrave_yx_watermark(img):
    """
    Engrave 'yx' at lower-center with:
    - Soft recessed dark shadow
    - Crisp sterling-silver outer halo
    - Bright sterling-silver metallic rim (#F4F7FA)
    - Deep obsidian black inner core (#08090B)
    """
    size = img.size[0]
    text = "yx"
    font_size = int(size * 0.148)
    font = load_watermark_font(font_size)

    tmp = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    td = ImageDraw.Draw(tmp)
    stroke_w = int(font_size * 0.056)
    bbox = td.textbbox((0, 0), text, font=font, stroke_width=stroke_w)
    tw = bbox[2] - bbox[0]
    th = bbox[3] - bbox[1]

    tx = (size - tw) / 2.0 - bbox[0]
    target_cy = size * 0.822
    ty = target_cy - th / 2.0 - bbox[1]

    # Soft dark ambient backing for sharp silver contrast against blue-green plate
    pad_x = int(tw * 0.28)
    pad_y = int(th * 0.14)
    px0 = (size - tw) / 2.0 - pad_x
    px1 = (size + tw) / 2.0 + pad_x
    py0 = target_cy - th / 2.0 - pad_y
    py1 = target_cy + th / 2.0 + pad_y
    plaque_blur = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(plaque_blur).ellipse([px0, py0, px1, py1], fill=(2, 12, 18, 170))
    plaque_blur = plaque_blur.filter(ImageFilter.GaussianBlur(34))
    img = Image.alpha_composite(img, plaque_blur)

    # Engraved dark drop shadow
    shadow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.text((tx + 6, ty + 8), text, font=font, fill=(2, 6, 10, 220),
            stroke_width=stroke_w + 4, stroke_fill=(2, 6, 10, 220))
    shadow = shadow.filter(ImageFilter.GaussianBlur(12))
    img = Image.alpha_composite(img, shadow)

    # Soft sterling-silver outer glow halo
    halo = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    hd = ImageDraw.Draw(halo)
    hd.text((tx, ty), text, font=font, fill=(214, 232, 238, 185),
            stroke_width=stroke_w + 10, stroke_fill=(206, 228, 236, 190))
    halo = halo.filter(ImageFilter.GaussianBlur(20))
    img = Image.alpha_composite(img, halo)

    # Crisp sterling-silver metallic rim
    rim = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rim)
    rd.text((tx, ty), text, font=font, fill=(244, 248, 252, 255),
            stroke_width=stroke_w, stroke_fill=(244, 248, 252, 255))
    grad = Image.new("RGBA", (size, size), (244, 248, 252, 255))
    gd = ImageDraw.Draw(grad)
    y_start = int(target_cy - th * 0.65)
    y_end = int(target_cy + th * 0.65)
    for y in range(max(0, y_start), min(size, y_end)):
        t = (y - y_start) / float(max(1, y_end - y_start))
        if t < 0.5:
            u = t * 2.0
            rv = int(252 - 12 * u)
            gv = int(254 - 8 * u)
            bv = int(255 - 4 * u)
        else:
            u = (t - 0.5) * 2.0
            rv = int(240 - 48 * u)
            gv = int(246 - 42 * u)
            bv = int(251 - 36 * u)
        gd.line([0, y, size, y], fill=(rv, gv, bv, 255))
    rim = Image.composite(grad, Image.new("RGBA", (size, size), (0, 0, 0, 0)), rim.split()[3])
    img = Image.alpha_composite(img, rim)

    # Deep obsidian black inner core ("白银内黑芯颜色")
    core = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    cd = ImageDraw.Draw(core)
    cd.text((tx, ty), text, font=font, fill=(8, 9, 12, 255))
    core_hl = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    chd = ImageDraw.Draw(core_hl)
    chd.text((tx, ty - 2), text, font=font, fill=(44, 54, 62, 110))
    core_mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(core_mask).rectangle([0, int(target_cy - th * 0.55), size, int(target_cy - th * 0.05)], fill=120)
    core_hl.putalpha(ImageChops.multiply(core_hl.split()[3], core_mask))

    img = Image.alpha_composite(img, core)
    img = Image.alpha_composite(img, core_hl)
    return img


def build_assets():
    os.makedirs(BUILD, exist_ok=True)
    img = load_base_image(SIZE)

    mask = make_squircle_mask(SIZE, radius_ratio=0.22)
    img.putalpha(ImageChops.multiply(img.split()[3], mask))
    img = draw_metallic_bevel_rim(img, mask)
    img = engrave_yx_watermark(img)

    logo_512 = img.resize((512, 512), Image.LANCZOS)
    logo_192 = img.resize((192, 192), Image.LANCZOS)

    logo_path = os.path.join(BUILD, "logo.png")
    i512_path = os.path.join(BUILD, "icon-512.png")
    i192_path = os.path.join(BUILD, "icon-192.png")
    ico_path = os.path.join(BUILD, "icon.ico")

    logo_512.save(logo_path, "PNG")
    logo_512.save(i512_path, "PNG")
    logo_192.save(i192_path, "PNG")
    logo_512.save(ico_path, format="ICO", sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])

    print("Saved:", logo_path, os.path.getsize(logo_path))
    print("Saved:", i512_path, os.path.getsize(i512_path))
    print("Saved:", i192_path, os.path.getsize(i192_path))
    print("Saved:", ico_path, os.path.getsize(ico_path))


if __name__ == "__main__":
    build_assets()
