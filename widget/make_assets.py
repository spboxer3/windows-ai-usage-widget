"""產生 MSIX app 圖示與各 widget 的 icon / screenshot。"""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = r"C:\Users\rolandchien\ai-usage-widget\widget"
IMG = os.path.join(ROOT, "Images")
PA = os.path.join(ROOT, "ProviderAssets")
os.makedirs(IMG, exist_ok=True)
os.makedirs(PA, exist_ok=True)

ACCENT = (37, 99, 235, 255)
GREEN = (22, 163, 74, 255)
ORANGE = (217, 119, 6, 255)

TOOLS = {
    "codex":  {"bg": (16, 163, 127, 255), "letter": "Cx"},   # OpenAI 綠
    "claude": {"bg": (217, 119, 6, 255),  "letter": "Cl"},   # Claude 橙
    "agy":    {"bg": (37, 99, 235, 255),  "letter": "Ag"},   # 藍
}

def font(px):
    for name in ("segoeuib.ttf", "arialbd.ttf", "seguisb.ttf"):
        try:
            return ImageFont.truetype(name, px)
        except Exception:
            continue
    return ImageFont.load_default()

def gauge(size, bg):
    """圓底 + 三色弧的儀表圖示。"""
    s = size * 4
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    pad = int(s * 0.05)
    d.ellipse([pad, pad, s - pad, s - pad], fill=bg)
    ipad = int(s * 0.24)
    d.ellipse([ipad, ipad, s - ipad, s - ipad], fill=(255, 255, 255, 255))
    cx = cy = s / 2
    rw = int(s * 0.07)
    for r, col, sweep in [(s*0.34, GREEN, 250), (s*0.27, ORANGE, 190), (s*0.20, ACCENT, 290)]:
        d.arc([cx-r, cy-r, cx+r, cy+r], 130, 130+sweep, fill=col, width=rw)
    cd = int(s*0.045)
    d.ellipse([cx-cd, cy-cd, cx+cd, cy+cd], fill=(28, 30, 33, 255))
    return img.resize((size, size), Image.LANCZOS)

def letter_icon(size, bg, text):
    s = size * 4
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rad = int(s * 0.22)
    d.rounded_rectangle([0, 0, s, s], radius=rad, fill=bg)
    f = font(int(s * 0.5))
    tb = d.textbbox((0, 0), text, font=f)
    tw, th = tb[2]-tb[0], tb[3]-tb[1]
    d.text(((s-tw)/2 - tb[0], (s-th)/2 - tb[1]), text, font=f, fill=(255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)

def bar_img(d, x, y, w, h, remaining, color):
    d.rounded_rectangle([x, y, x+w, y+h], radius=h//2, fill=(233, 236, 239, 255))
    fw = int(w * max(0, min(100, remaining)) / 100)
    if fw > h:
        d.rounded_rectangle([x, y, x+fw, y+h], radius=h//2, fill=color)

def screenshot(name, title, rows):
    """rows: list of (label, remaining, color)"""
    W, H = 320, 300
    img = Image.new("RGBA", (W, H), (245, 246, 248, 255))
    d = ImageDraw.Draw(img)
    # 卡片
    d.rounded_rectangle([12, 12, W-12, H-12], radius=16, fill=(255, 255, 255, 255), outline=(227, 230, 234, 255), width=2)
    d.text((30, 30), title, font=font(22), fill=(28, 30, 33, 255))
    y = 78
    for (label, rem, color) in rows:
        d.text((30, y), label, font=font(15), fill=(107, 114, 128, 255))
        d.text((W-30-70, y), f"剩 {rem}%", font=font(15), fill=color)
        bar_img(d, 30, y+24, W-60, 12, rem, color)
        y += 60
    img.save(os.path.join(PA, name))

# --- app tiles ---
g = gauge(256, ACCENT)
g.resize((50, 50), Image.LANCZOS).save(os.path.join(IMG, "StoreLogo.png"))
g.resize((150, 150), Image.LANCZOS).save(os.path.join(IMG, "Square150x150Logo.png"))
g.resize((44, 44), Image.LANCZOS).save(os.path.join(IMG, "Square44x44Logo.png"))
# wide tile：置中 gauge
wide = Image.new("RGBA", (310, 150), (0, 0, 0, 0))
wide.paste(g.resize((130, 130), Image.LANCZOS), (90, 10), g.resize((130, 130), Image.LANCZOS))
wide.save(os.path.join(IMG, "Wide310x150Logo.png"))

# --- provider icon ---
gauge(64, ACCENT).save(os.path.join(PA, "provider_icon.png"))

# --- per-tool icons ---
for key, t in TOOLS.items():
    letter_icon(64, t["bg"], t["letter"]).save(os.path.join(PA, f"{key}_icon.png"))

# --- screenshots ---
screenshot("codex_screenshot.png", "Codex", [("5h", 99, GREEN), ("1w", 75, GREEN)])
screenshot("claude_screenshot.png", "Claude", [("5h", 84, GREEN), ("7d", 98, GREEN)])
screenshot("agy_screenshot.png", "Agy", [("gemini-3-pro-high", 40, ORANGE), ("claude-sonnet-4-5", 100, GREEN), ("gemini-2.5-flash", 100, GREEN)])

print("assets written")
