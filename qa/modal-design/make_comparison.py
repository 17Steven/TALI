from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(r"E:\Jhonny\TALI")
reference = Image.open(root / "qa" / "video-reference" / "frame-35.png").convert("RGB")
implementation = Image.open(root / "qa" / "modal-design" / "release-movement-modal.png").convert("RGB")

# Compare the same component state: the complete movement form card in each source.
reference_card = reference.crop((1054, 327, 1378, 912))
implementation_card = implementation.crop((42, 377, 1038, 2098))

target_height = 1000

def fit(card: Image.Image) -> Image.Image:
    width = round(card.width * target_height / card.height)
    return card.resize((width, target_height), Image.Resampling.LANCZOS)

reference_card = fit(reference_card)
implementation_card = fit(implementation_card)

canvas = Image.new("RGB", (1320, 1135), "#173E45")
draw = ImageDraw.Draw(canvas)
font = ImageFont.load_default(size=24)

def panel(card: Image.Image, x: int, title: str) -> None:
    panel_width = 620
    draw.rounded_rectangle((x, 72, x + panel_width, 1098), radius=24, fill="#F4FBFA")
    draw.text((x + 24, 22), title, fill="white", font=font)
    card_x = x + (panel_width - card.width) // 2
    canvas.paste(card, (card_x, 85))

panel(reference_card, 25, "Referencia del video")
panel(implementation_card, 675, "TALI MAUI")

output = root / "qa" / "modal-design" / "comparison-movement.png"
canvas.save(output, optimize=True)
print(output)
