"""Draws the Claude Activity buddy, an original 16x16 pixel character, as one looping GIF per status.

The two needs-you scenes (clear: walking in the sun; stop: waiting at a stop sign) use a 24x24 canvas.
Run from the repository root:  python3 tools/buddy/make_buddy.py
Writes tools/buddy/gifs/<status>.gif, which the plugin project embeds in its DLL (and a preview sheet next to this script).
Requires Pillow.
"""
from pathlib import Path

from PIL import Image

SIZE = 16
SCALE = 16  # 256 px, scaled with nearest neighbour so pixels stay crisp
OUT = Path(__file__).resolve().parent / "gifs"

PALETTE = {
    "outline": (139, 61, 36),
    "body": (217, 119, 87),
    "shine": (244, 178, 150),
    "eye": (11, 18, 32),
    "glint": (255, 255, 255),
    "cheek": (190, 72, 62),
    "stem": (148, 163, 184),
    "keyboard": (71, 85, 105),
    "key": (203, 213, 225),
    "key_lit": (255, 255, 255),
    "tool": (203, 213, 225),
    "tool_dark": (100, 116, 139),
    "spark": (250, 204, 21),
    "alert": (245, 158, 11),
    "zzz": (226, 232, 240),
    "green": (34, 197, 94),
    "amber": (245, 158, 11),
    "slate": (100, 116, 139),
    "grey_outline": (75, 85, 99),
    "grey_body": (107, 114, 128),
    "grey_shine": (156, 163, 175),
    "sun": (250, 204, 21),
    "sun_core": (253, 224, 71),
    "grass": (34, 197, 94),
    "grass_dark": (21, 128, 61),
    "sign": (220, 38, 38),
    "sign_rim": (255, 255, 255),
    "pole": (148, 163, 184),
    "road": (100, 116, 139),
}

SCENE = 24  # the needs-you scenes get a bigger canvas, with the buddy standing in it


class Frame:
    """A canvas of `size` pixels. `put` draws the buddy, shifted by (ox, oy); `scene` draws the backdrop."""

    def __init__(self, size=SIZE, ox=0, oy=0):
        self.size, self.ox, self.oy = size, ox, oy
        self.pixels = {}

    def put(self, x, y, colour):
        self.scene(x + self.ox, y + self.oy, colour)

    def scene(self, x, y, colour):
        if 0 <= x < self.size and 0 <= y < self.size:
            self.pixels[(x, y)] = colour

    def image(self):
        img = Image.new("RGBA", (self.size, self.size), (0, 0, 0, 0))
        for (x, y), colour in self.pixels.items():
            img.putpixel((x, y), PALETTE[colour] + (255,))
        # Every GIF comes out 256 px wide, whatever its canvas.
        return img.resize((256, 256), Image.NEAREST)


def body(f, dy=0, bulb="green", grey=False, eyes="open", mouth="smile", cheeks=True, feet="stand"):
    outline, fill, shine = ("grey_outline", "grey_body", "grey_shine") if grey else ("outline", "body", "shine")
    # antenna
    f.put(7, 2 + dy, "stem")
    f.put(8, 2 + dy, "stem")
    for x, y in [(7, 0), (8, 0), (6, 1), (7, 1), (8, 1), (9, 1)]:
        f.put(x, y + dy, bulb)
    # body: rounded rectangle x 3..12, y 3..12
    for y in range(3, 13):
        for x in range(3, 13):
            corner = (x in (3, 12)) and (y in (3, 12))
            if corner:
                continue
            edge = x in (3, 12) or y in (3, 12) or ((x in (4, 11)) and (y in (3, 12)))
            f.put(x, y + dy, outline if edge else fill)
    for x, y in [(5, 4), (6, 4), (4, 5)]:
        f.put(x, y + dy, shine)
    # feet: standing, or the two halves of a step
    for x in {"stand": (4, 5, 10, 11), "stride": (2, 3, 12, 13), "pass": (5, 6, 9, 10)}[feet]:
        f.put(x, 13 + dy, outline)
    # face
    if eyes == "open":
        for ex in (5, 9):
            for x in (ex, ex + 1):
                for y in (6, 7):
                    f.put(x, y + dy, "eye")
            f.put(ex, 6 + dy, "glint")
    elif eyes == "down":
        for ex in (5, 9):
            for x in (ex, ex + 1):
                for y in (7, 8):
                    f.put(x, y + dy, "eye")
            f.put(ex, 7 + dy, "glint")
    elif eyes == "wide":
        for ex in (5, 9):
            for x in (ex, ex + 1):
                for y in (5, 6, 7):
                    f.put(x, y + dy, "eye")
            f.put(ex, 5 + dy, "glint")
    elif eyes == "closed":
        for ex in (5, 9):
            f.put(ex, 7 + dy, "eye")
            f.put(ex + 1, 7 + dy, "eye")
    if mouth == "smile":
        for x, y in [(6, 9), (7, 10), (8, 10), (9, 9)]:
            f.put(x, y + dy, "eye")
    elif mouth == "o":
        for x, y in [(7, 9), (8, 9), (7, 10), (8, 10)]:
            f.put(x, y + dy, "eye")
    elif mouth == "flat":
        f.put(7, 10 + dy, "eye")
        f.put(8, 10 + dy, "eye")
    if cheeks:
        f.put(4, 9 + dy, "cheek")
        f.put(11, 9 + dy, "cheek")


def arm(f, side, pose, dy=0, colour="outline"):
    x = 2 if side == "left" else 13
    if pose == "down":
        f.put(x, 9 + dy, colour)
        f.put(x, 10 + dy, colour)
    elif pose == "up":
        f.put(x, 6 + dy, colour)
        f.put(x, 5 + dy, colour)
    elif pose == "type":
        f.put(x, 11 + dy, colour)
        f.put(x, 12 + dy, colour)
        f.put(x, 13 + dy, colour)
    elif pose == "rest":
        f.put(x, 10 + dy, colour)


def keyboard(f, lit):
    for x in range(2, 14):
        f.put(x, 14, "keyboard")
    for x in range(3, 13, 2):
        f.put(x, 15, "key_lit" if x == lit else "key")


def working():
    frames = []
    for i, lit in enumerate([4, 9, 6, 11]):
        f = Frame()
        body(f, bulb="green", eyes="down", mouth="flat")
        left_down = i % 2 == 0
        arm(f, "left", "type" if left_down else "down")
        arm(f, "right", "down" if left_down else "type")
        keyboard(f, lit)
        frames.append((f, 160))
    return frames


def tool():
    frames = []
    swings = [
        [(14, 4), (14, 5), (14, 6), (13, 7), (15, 3), (13, 3)],
        [(14, 6), (14, 7), (15, 5), (13, 8), (15, 7)],
        [(13, 11), (14, 11), (15, 11), (15, 10), (15, 12)],
    ]
    for i, swing in enumerate(swings + [swings[1]]):
        f = Frame()
        body(f, bulb="green", eyes="open", mouth="flat")
        arm(f, "left", "down")
        f.put(13, 9, "outline")
        for x, y in swing:
            f.put(x, y, "tool")
        f.put(swing[0][0], swing[0][1], "tool_dark")
        if i == 2:
            for x, y in [(14, 13), (15, 14), (13, 14), (15, 12)]:
                f.put(x, y, "spark")
        frames.append((f, 140 if i != 2 else 220))
    return frames


def bubble(f, on):
    if not on:
        return
    for x in range(0, 3):
        for y in range(0, 6):
            f.put(x, y, "alert")
    for y in (1, 2):
        f.put(1, y, "glint")
    f.put(1, 4, "glint")


def waiting():
    frames = []
    for i in range(4):
        f = Frame()
        dy = 0 if i % 2 == 0 else -1
        body(f, dy=dy, bulb="amber", eyes="wide", mouth="o")
        arm(f, "left", "down", dy)
        arm(f, "right", "up" if i % 2 == 0 else "down", dy)
        bubble(f, on=i < 3)
        frames.append((f, 260))
    return frames


def z(f, x, y):
    for dx in range(3):
        f.put(x + dx, y, "zzz")
        f.put(x + dx, y + 4, "zzz")
    f.put(x + 2, y + 1, "zzz")
    f.put(x + 1, y + 2, "zzz")
    f.put(x, y + 3, "zzz")


def idle():
    frames = []
    for i in range(4):
        f = Frame()
        dy = 0 if i < 2 else 1
        body(f, dy=dy, bulb="slate", eyes="closed", mouth="flat", cheeks=True)
        arm(f, "left", "rest", dy)
        arm(f, "right", "rest", dy)
        if i >= 1:
            z(f, 13, max(0, 3 - i))
        frames.append((f, 450))
    return frames


def none():
    frames = []
    for i in range(2):
        f = Frame()
        body(f, dy=i, bulb="grey_outline", grey=True, eyes="closed", mouth="flat", cheeks=False)
        arm(f, "left", "rest", i, "grey_outline")
        arm(f, "right", "rest", i, "grey_outline")
        frames.append((f, 900))
    return frames


def sun(f, bright):
    """A sun in the top-left corner whose rays pulse."""
    for x in range(2, 6):
        for y in range(2, 6):
            if (x in (2, 5)) and (y in (2, 5)):
                continue
            f.scene(x, y, "sun_core" if (x, y) in ((3, 3), (3, 4), (4, 3)) else "sun")
    rays = [(3, 0), (4, 0), (0, 3), (0, 4), (7, 3), (7, 4), (3, 7), (4, 7)] if bright else \
        [(1, 1), (6, 1), (1, 6), (6, 6)]
    for x, y in rays:
        f.scene(x, y, "sun")


def clear():
    """All clear: the buddy smiles and walks along the grass in the sunshine."""
    frames = []
    for i in range(4):
        f = Frame(SCENE, ox=6, oy=7)
        step = i % 2 == 0
        dy = 0 if step else -1
        sun(f, bright=i < 2)
        for x in range(SCENE):
            f.scene(x, 21, "grass")
            f.scene(x, 22, "grass_dark")
        # tufts drift backwards so he looks like he is moving forwards
        for base in (2, 10, 18):
            f.scene((base - 2 * i) % SCENE, 20, "grass")
        body(f, dy=dy, bulb="green", eyes="open", mouth="smile", feet="stride" if step else "pass")
        arm(f, "left", "down" if step else "rest", dy)
        arm(f, "right", "rest" if step else "down", dy)
        frames.append((f, 220))
    return frames


def stop_sign(f):
    """An octagonal stop sign on a pole, rimmed in white so it shows on the red tile."""
    rows = {1: (3, 7), 2: (2, 8), 3: (1, 9), 4: (1, 9), 5: (1, 9), 6: (1, 9), 7: (2, 8), 8: (3, 7)}
    for y, (a, b) in rows.items():
        for x in range(a, b + 1):
            # the rim follows the eight sides, diagonals included
            rim = y in (1, 8) or x in (a, b) or (y == 2 and x in (3, 7)) or (y == 7 and x in (3, 7))
            f.scene(x, y, "sign_rim" if rim else "sign")
    for y in range(9, 21):
        f.scene(5, y, "pole")


def exclaim(f, x, y):
    for dy in range(3):
        f.scene(x, y + dy, "sun")
    f.scene(x, y + 4, "sun")


def stop():
    """Needs you: the buddy waits at a stop sign, tapping a foot, with ! popping out of him."""
    frames = []
    bursts = [[(20, 2)], [(20, 1), (22, 4)], [(21, 0), (23, 3)], [(22, 2)]]
    for i, burst in enumerate(bursts):
        f = Frame(SCENE, ox=9, oy=7)
        stop_sign(f)
        for x in range(SCENE):
            f.scene(x, 21, "road")
        tap = i % 2 == 1
        body(f, bulb="amber", eyes="wide", mouth="o", feet="stand")
        if tap:  # lift the right foot
            f.put(10, 13, "road")
            f.put(11, 13, "road")
            f.put(10, 12, "outline")
            f.put(11, 12, "outline")
        arm(f, "left", "down")
        arm(f, "right", "down")
        for x, y in burst:
            exclaim(f, x, y)
        frames.append((f, 300))
    return frames


def save(name, frames):
    images = [f.image() for f, _ in frames]
    durations = [d for _, d in frames]
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / f"{name}.gif"
    images[0].save(path, save_all=True, append_images=images[1:], duration=durations, loop=0, disposal=2, optimize=False)
    return images


def main():
    sheet = []
    animations = [("working", working), ("tool", tool), ("waiting", waiting), ("idle", idle), ("none", none),
                  ("clear", clear), ("stop", stop)]
    for name, make in animations:
        sheet.append(save(name, make()))
        print(f"wrote {OUT / (name + '.gif')}")
    # one row per animation, every frame, on the deck's dark face (the stop scene on the red it shows on)
    width = max(len(frames) for frames in sheet)
    preview = Image.new("RGBA", (width * 256, len(sheet) * 256), (24, 24, 27, 255))
    for row, frames in enumerate(sheet):
        for col, img in enumerate(frames):
            if animations[row][0] == "stop":
                preview.paste((239, 68, 68, 255), (col * 256, row * 256, col * 256 + 256, row * 256 + 256))
            preview.alpha_composite(img, (col * 256, row * 256))
    preview.save(Path(__file__).with_name("preview.png"))


if __name__ == "__main__":
    main()
