from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = Path(__file__).resolve().parent
REGULAR = r"C:\Windows\Fonts\msyh.ttc"
BOLD = r"C:\Windows\Fonts\msyhbd.ttc"
VARIANTS = [
    ("A", "清透极简", 0.40, "none", "纯白无图标 · 更轻、更通透"),
    ("B", "电池标识", 0.60, "battery", "保留电池图标 · 更容易识别"),
    ("C", "柔白箭头", 0.75, "arrow", "小箭头提示展开 · 轮廓更明显"),
]


def font(size, bold=False):
    return ImageFont.truetype(BOLD if bold else REGULAR, size)


def text(canvas, xy, value, size, color="#203047", bold=False):
    ImageDraw.Draw(canvas).text(xy, value, fill=color, font=font(size, bold))


def wallpaper(width, height, light):
    top, bottom = ((218, 226, 237), (164, 188, 210)) if light else ((39, 56, 83), (95, 119, 149))
    strip = Image.new("RGB", (1, height))
    for y in range(height):
        t = y / max(1, height - 1)
        strip.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    bg = strip.resize((width, height)).convert("RGBA")
    decor = Image.new("RGBA", bg.size)
    d = ImageDraw.Draw(decor)
    d.polygon([(width * .35, height), (width, height * .28), (width, height * .54), (width * .61, height)],
              fill=(167, 192, 215, 95) if not light else (106, 147, 183, 65))
    d.polygon([(width * .69, 0), (width, 0), (width, height * .16), (width * .26, height)],
              fill=(16, 37, 64, 65) if not light else (241, 247, 255, 105))
    bg = Image.alpha_composite(bg, decor)
    return bg


def oval(variant, magnification):
    # All designs are true ellipses, not rounded rectangles. Supersampling keeps
    # both the 28x72-pixel version and the enlarged detail smooth.
    _, _, opacity, icon, _ = variant
    aa = 4
    scale = magnification * aa
    width, height = 28 * scale, 72 * scale
    layer = Image.new("RGBA", (width, height))
    d = ImageDraw.Draw(layer)
    d.ellipse((0, 0, width - 1, height - 1), fill=(255, 255, 255, round(opacity * 255)),
              outline=(255, 255, 255, 160), width=max(1, round(scale * .55)))
    ink = (66, 82, 102, 205)
    if icon == "battery":
        s = scale
        d.rounded_rectangle((7*s, 31*s, 19*s, 40*s), radius=1.3*s, outline=ink, width=round(1.25*s))
        d.rounded_rectangle((19.5*s, 33.5*s, 21*s, 37.5*s), radius=.5*s, fill=ink)
        d.rounded_rectangle((9.5*s, 33.5*s, 15.5*s, 37.5*s), radius=.5*s, fill=ink)
    elif icon == "arrow":
        s = scale
        points = [(16*s, 31*s), (11*s, 36*s), (16*s, 41*s)]
        d.line(points, fill=ink, width=round(1.45*s), joint="curve")
        r = .72*s
        for x, y in points:
            d.ellipse((x-r, y-r, x+r, y+r), fill=ink)
    return layer.resize((28 * magnification, 72 * magnification), Image.Resampling.LANCZOS)


def desktop(variant, width, height, magnification, light=False):
    bg = wallpaper(width, height, light)
    # A subtle sample desktop window gives the translucent white a useful context.
    d = ImageDraw.Draw(bg)
    panel = (20, 27, min(width - 116, 243), height - 28)
    d.rounded_rectangle(panel, radius=10, fill=(237, 242, 249, 255) if light else (53, 69, 91, 255))
    d.rounded_rectangle((panel[0]+17, panel[1]+18, panel[0]+84, panel[1]+24), radius=3,
                        fill=(166, 181, 199, 255) if light else (141, 159, 182, 255))
    for i, line_width in enumerate((150, 116, 135)):
        y = panel[1] + 54 + i * 21
        if y+5 < panel[3]-12:
            d.rounded_rectangle((panel[0]+17, y, panel[0]+17+line_width, y+5), radius=2,
                                fill=(198, 208, 222, 255) if light else (86, 104, 129, 255))
    shape = oval(variant, magnification)
    x, y = width - shape.width, (height - shape.height) // 2
    # An understated shadow is separate from the translucent white fill.
    shadow = Image.new("RGBA", bg.size)
    sd = ImageDraw.Draw(shadow)
    sd.ellipse((x+1, y+3, x+shape.width, y+shape.height+3), fill=(6, 20, 41, 30))
    bg = Image.alpha_composite(bg, shadow.filter(ImageFilter.GaussianBlur(3*magnification)))
    bg.alpha_composite(shape, (x, y))
    return bg


def main():
    board = Image.new("RGB", (1440, 1010), "#f5f7fb")
    text(board, (64, 35), "半透明白色椭圆 · 侧边栏预览", 43, bold=True)
    text(board, (66, 106), "收起后的小标签｜右侧贴边示意｜选定样式后再应用", 23, "#66748a")
    text(board, (64, 171), "放大细节（3 倍）", 22, "#69788c")
    for index, variant in enumerate(VARIANTS):
        key, title, opacity, _, detail = variant
        x = 64 + index * 448
        text(board, (x, 218), key + "  " + title, 29, bold=True)
        view = desktop(variant, 416, 320, 3)
        board.paste(view.convert("RGB"), (x, 274))
        text(board, (x, 613), f"白色不透明度 {opacity:.0%}", 23, "#34465d")
        text(board, (x, 652), detail, 20, "#738095")
    text(board, (64, 713), "小尺寸效果（原图中为 28 × 72 像素）", 22, "#69788c")
    for index, variant in enumerate(VARIANTS):
        x = 64 + index * 448
        board.paste(desktop(variant, 416, 174, 1, light=True).convert("RGB"), (x, 758))
    text(board, (64, 963), "桌面背景为效果示意；聊天中的图片缩放可能改变显示大小。", 18, "#7e899a")
    comparison = OUT / "white-ellipse-options.png"
    board.save(comparison)
    print(comparison)

    for variant in VARIANTS:
        key, title, opacity, _, detail = variant
        card = Image.new("RGB", (720, 790), "#f5f7fb")
        text(card, (44, 30), key + "  " + title, 36, bold=True)
        text(card, (44, 89), f"半透明白色椭圆 · 不透明度 {opacity:.0%}", 23, "#66748a")
        card.paste(desktop(variant, 632, 344, 3).convert("RGB"), (44, 150))
        text(card, (44, 511), detail, 24, "#34465d")
        text(card, (44, 561), "小尺寸效果（28 × 72 像素）", 22, "#69788c")
        card.paste(desktop(variant, 632, 150, 1, light=True).convert("RGB"), (44, 606))
        path = OUT / f"white-ellipse-{key.lower()}.png"
        card.save(path)
        print(path)


if __name__ == "__main__":
    main()
