"""Give each open port the same boundary pixels as its mating straight pipe."""
from pathlib import Path
import sys

from PIL import Image


def finish(directory, connections):
    with Image.open(directory / "HeatingPipe_Horizontal.png") as horizontal, \
            Image.open(directory / "HeatingPipe_Vertical.png") as vertical:
        w, h = horizontal.size
        edges = {
            "N": (vertical, (0, 0, w, 4)),
            "E": (horizontal, (w - 4, 0, w, h)),
            "S": (vertical, (0, h - 4, w, h)),
            "W": (horizontal, (0, 0, 4, h)),
        }
        for sides in connections:
            path = directory / f"HeatingPipe_Junction{sides}.png"
            with Image.open(path) as original:
                image = original.copy()
            for side, (straight, box) in edges.items():
                alpha = image.crop(box).getchannel("A")
                if side in sides:
                    port = straight.crop(box)
                    if alpha.tobytes() != port.getchannel("A").tobytes():
                        raise ValueError(f"{path.name}: misaligned {side} port")
                    image.paste(port, box)
                elif alpha.getbbox():
                    raise ValueError(f"{path.name}: unexpected {side} port")
            image.save(path, compress_level=8)


if __name__ == "__main__":
    finish(Path(sys.argv[1]), sys.argv[2:])
