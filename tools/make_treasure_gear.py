#!/usr/bin/env python3
"""Draw the transparent bronze/gold gear icon used by treasure animations."""

from __future__ import annotations

import math
from pathlib import Path

from PIL import Image, ImageDraw


SIZE = 480  # supersampled 3x for smooth edges
OUT = Path("game/assets/ui/treasure_gear.png")


def gear_points(cx: float, cy: float, outer: float, root: float, teeth: int) -> list[tuple[float, float]]:
    points: list[tuple[float, float]] = []
    for i in range(teeth * 4):
        phase = i % 4
        radius = outer if phase in (1, 2) else root
        angle = 2 * math.pi * i / (teeth * 4)
        points.append((cx + radius * math.cos(angle), cy + radius * math.sin(angle)))
    return points


def circle(draw: ImageDraw.ImageDraw, cx: int, cy: int, radius: int, fill: tuple[int, int, int, int]) -> None:
    draw.ellipse((cx - radius, cy - radius, cx + radius, cy + radius), fill=fill)


def main() -> None:
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    c = SIZE // 2

    # Dark rim, then a warm bronze body and bright inner ring.
    draw.polygon(gear_points(c, c, 218, 172, 14), fill=(45, 28, 12, 255))
    draw.polygon(gear_points(c, c, 206, 162, 14), fill=(150, 96, 35, 255))
    draw.polygon(gear_points(c, c, 190, 150, 14), fill=(224, 170, 78, 255))
    circle(draw, c, c, 164, (45, 28, 12, 255))
    circle(draw, c, c, 156, (214, 157, 68, 255))
    circle(draw, c, c, 132, (84, 49, 21, 255))
    circle(draw, c, c, 118, (183, 124, 48, 255))
    circle(draw, c, c, 75, (38, 23, 11, 255))
    circle(draw, c, c, 59, (0, 0, 0, 0))

    # Six spokes / recessed slots for a readable mechanical silhouette.
    for i in range(6):
        angle = math.radians(i * 60 + 30)
        dx, dy = math.cos(angle), math.sin(angle)
        px, py = -dy, dx
        inner, outer = 82, 118
        half = 20
        points = [
            (c + dx * inner + px * half, c + dy * inner + py * half),
            (c + dx * outer + px * half, c + dy * outer + py * half),
            (c + dx * outer - px * half, c + dy * outer - py * half),
            (c + dx * inner - px * half, c + dy * inner - py * half),
        ]
        draw.polygon(points, fill=(30, 18, 9, 255))
        draw.line(points + [points[0]], fill=(255, 216, 128, 170), width=3)

    # Highlight arcs on the upper-left of the rim and hub.
    draw.arc((c - 196, c - 196, c + 196, c + 196), start=196, end=278, fill=(255, 238, 170, 230), width=10)
    draw.arc((c - 150, c - 150, c + 150, c + 150), start=190, end=255, fill=(255, 242, 188, 220), width=7)
    draw.arc((c - 186, c - 186, c + 186, c + 186), start=24, end=126, fill=(79, 43, 15, 180), width=9)

    # Small rivet dots around the outer ring.
    for i in range(14):
        angle = 2 * math.pi * (i + 0.5) / 14
        x = c + 181 * math.cos(angle)
        y = c + 181 * math.sin(angle)
        circle(draw, int(x), int(y), 7, (70, 38, 14, 220))
        circle(draw, int(x - 1), int(y - 2), 3, (255, 228, 152, 190))

    OUT.parent.mkdir(parents=True, exist_ok=True)
    image.resize((160, 160), Image.Resampling.LANCZOS).save(OUT)
    print(f"wrote {OUT} (160x160 RGBA)")


if __name__ == "__main__":
    main()
