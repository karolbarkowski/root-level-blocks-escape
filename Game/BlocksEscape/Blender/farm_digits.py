# The level map's digits (and dash) in the game font, as pictures: python farm_digits.py <out folder>  (needs Pillow)
# All share one height: capitals 44 pixels tall with 7 around them for the outline, which LevelMap counts on.
import os, sys
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); K = 4; CAP, PAD = 44*K, 7*K
path = os.path.join(HERE, "..", "Assets", "Fonts", "SupplyCenter.ttf"); size = 100
box = ImageFont.truetype(path, 1000).getbbox("0", anchor="ls"); font = ImageFont.truetype(path, round(1000*CAP/(box[3]-box[1])))
for ch in "0123456789-":
    b = font.getbbox(ch, anchor="ls"); w = b[2]-b[0]+2*PAD; im = Image.new("RGBA", (-(-w//K)*K, CAP+2*PAD), (107, 59, 30, 0)); d = ImageDraw.Draw(im)
    d.text((PAD-b[0], PAD+CAP), ch, font=font, anchor="ls", fill="#FFF6E0", stroke_width=5*K, stroke_fill="#6B3B1E"); d.text((PAD-b[0], PAD+CAP), ch, font=font, anchor="ls", fill="#FFF6E0")
    im.resize((im.width//K, im.height//K), Image.LANCZOS).save(os.path.join(sys.argv[1], f"digit_{'dash' if ch == '-' else ch}.png"))
