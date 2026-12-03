from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter
from render_ellipse_previews import wallpaper, text

OUT = Path(__file__).resolve().parent
VARIANTS = [
    ("原样", "原来的轮廓", 1.0, "original", "24 × 64 · 圆角 10"),
    ("A", "清透极简", .40, "none", "白色 40% · 无图标"),
    ("B", "保留原图标", .60, "original_icons", "白色 60% · 电池和箭头"),
    ("C", "柔白箭头", .75, "arrow", "白色 75% · 仅保留箭头"),
]


def capsule(variant, magnification):
    _, _, opacity, style, _ = variant
    aa = 4
    s = magnification * aa
    width, height = 24*s, 64*s
    layer = Image.new("RGBA", (width, height))
    d = ImageDraw.Draw(layer)
    original = style == "original"
    fill = (31, 42, 60, 255) if original else (255, 255, 255, round(opacity*255))
    border = (75, 105, 145, 255) if original else (255, 255, 255, 160)
    # Match Sidebar.TabPath: 24x64 logical pixels and 10-pixel circular corners.
    d.rounded_rectangle((0, 0, width-1, height-1), radius=10*s, fill=fill,
                        outline=border, width=max(1, round(.65*s)))
    ink = (106, 174, 255, 255) if original else (66, 82, 102, 205)
    if style in ("original", "original_icons"):
        d.rectangle((5*s, 18*s, 17*s, 26*s), outline=ink, width=round(1.5*s))
        d.rectangle((18*s, 20*s, 20*s, 24*s), fill=ink)
        d.rectangle((8*s, 20*s, 14*s, 24*s), fill=ink)
        points = [(14*s, 41*s), (10*s, 45*s), (14*s, 49*s)]
        d.line(points, fill=ink, width=round(1.5*s), joint="curve")
    elif style == "arrow":
        points = [(14*s, 27*s), (9*s, 32*s), (14*s, 37*s)]
        d.line(points, fill=ink, width=round(1.5*s), joint="curve")
    return layer.resize((24*magnification, 64*magnification), Image.Resampling.LANCZOS)


def desktop(variant, width, height, magnification, light=False):
    bg = wallpaper(width, height, light)
    d = ImageDraw.Draw(bg)
    panel = (18, 26, width-108, height-26)
    d.rounded_rectangle(panel, radius=10, fill=(237, 242, 249, 255) if light else (53, 69, 91, 255))
    ink = (198, 208, 222, 255) if light else (105, 125, 149, 255)
    for index, fraction in enumerate((.42, .75, .58, .68)):
        y = panel[1]+20+index*23
        if y+5 < panel[3]-12:
            d.rounded_rectangle((panel[0]+14, y, panel[0]+14+(panel[2]-panel[0]-28)*fraction, y+5), radius=2, fill=ink)
    shape = capsule(variant, magnification)
    x, y = width-shape.width, (height-shape.height)//2
    shadow = Image.new("RGBA", bg.size)
    ImageDraw.Draw(shadow).rounded_rectangle((x+1, y+3, x+shape.width, y+shape.height+3),
                                             radius=10*magnification, fill=(6, 20, 41, 25))
    bg = Image.alpha_composite(bg, shadow.filter(ImageFilter.GaussianBlur(2*magnification)))
    bg.alpha_composite(shape, (x, y))
    return bg.convert("RGB")


def main():
    board = Image.new("RGB", (1440, 990), "#f5f7fb")
    text(board, (60, 34), "保留原来的轮廓，改成半透明白色", 42, bold=True)
    text(board, (62, 104), "圆角长条形 · 中间侧边平直 · 原来的 24 × 64 比例", 23, "#66748a")
    text(board, (60, 163), "原样对照与新配色（3 倍放大）", 22, "#69788c")
    for index, variant in enumerate(VARIANTS):
        key, title, _, _, detail = variant
        x = 60+336*index
        label = title if index == 0 else key+"  "+title
        text(board, (x, 215), label, 27, bold=True)
        board.paste(desktop(variant, 312, 306, 3), (x, 272))
        text(board, (x, 601), detail, 20, "#52647b")
    text(board, (60, 674), "小尺寸效果（原图中为 24 × 64 像素）", 22, "#69788c")
    for index, variant in enumerate(VARIANTS):
        board.paste(desktop(variant, 312, 172, 1, light=True), (60+336*index, 722))
    text(board, (60, 934), "桌面背景为效果示意；当前仅预览，尚未应用到程序。", 19, "#7e899a")
    path = OUT / "white-capsule-options.png"
    board.save(path)
    print(path)

    for variant in VARIANTS[1:]:
        key, title, opacity, _, detail = variant
        card = Image.new("RGB", (720, 790), "#f5f7fb")
        text(card, (44, 30), key+"  "+title, 36, bold=True)
        text(card, (44, 89), f"原来的圆角长条形 · 白色不透明度 {opacity:.0%}", 23, "#66748a")
        card.paste(desktop(variant, 632, 344, 3), (44, 150))
        text(card, (44, 511), detail, 24, "#34465d")
        text(card, (44, 561), "小尺寸效果（24 × 64 像素）", 22, "#69788c")
        card.paste(desktop(variant, 632, 150, 1, light=True), (44, 606))
        path = OUT / f"white-capsule-{key.lower()}.png"
        card.save(path)
        print(path)


if __name__ == "__main__":
    main()
