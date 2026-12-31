"""Draws every picture file of the mark of فائد from one set of shapes.

Needs: pip install pillow resvg-py uharfbuzz fonttools skia-pathops
Run from the root of the repository: python3 docs/design/brand/make.py
The apps draw the same letters themselves, from packages/nuqla_core/lib/src/brand_mark.dart.
"""
import io
import json
import math
import re
from pathlib import Path

import pathops
import resvg_py
import uharfbuzz as hb
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont
from PIL import Image

ORANGE, BLACK, WHITE = '#FF6A04', '#000000', '#FFFFFF'
FONT = 'packages/nuqla_core/fonts/Alexandria-Bold.ttf'
NAMES = {'rider': 'فائد', 'captain': 'فائد كابتن', 'control': 'فائد الإدارة'}

# Measured from the owner's picture, in its own units; its black tile is 181..899 on both axes.
F = 'M298,445.5H419V478.9H337.8V522.1H410.6V555.2H337.8V625.9H298Z'
A = ('M505.3,541.2C505.3,534 505.9,528.1 500.5,522C496,516.9 489,515.8 482.5,515.8C467.1,515.8 463.4,518.9 458.6,531'
     'H423.8C425,523.5 425.8,517.4 429.5,511.1C432.7,505.6 437.3,501.3 442.5,497.75C454.1,489.9 468.65,487.1 482.5,487.1'
     'C509.2,487.1 537,497.5 541.5,527C542.3,533 542.4,539 542.4,545V625.9H506.8V607.6H505.9'
     'C500.7,613.5 496.5,618.5 489.5,622C481.8,625.9 473.1,627.85 464.5,627.85C439.7,627.85 418.15,614.3 418.15,587.5'
     'C418.15,540.8 472.1,545.35 505.3,541.2ZM505.3,564.9C491,566.1 455.2,564.2 455.2,583.5'
     'C455.2,595.2 464.9,600.25 475.5,600.25C484,600.25 493.3,598 499.3,591.5C502,588.5 503.7,584.6 504.5,580.7'
     'C505,578.3 505.3,576 505.3,573.5Z')
I = 'M558.8,490.4H597.2V625.9H558.8Z'
D = ('M708,506.8V443.2H745.7V625.9H709.3V604.2H708.5C698.1,619.2 686.8,627.9 667.5,627.9'
     'C628.7,627.9 608.4,592.7 608.4,557.5C608.4,522.6 628.9,487.15 667.5,487.15C676,487.15 683.8,488.65 691.4,492.5'
     'C694.6,494.2 697.5,496 700.3,498.5C703.1,501 705.5,503.9 708,506.8Z'
     'M647.1,557.4C647.1,567 649.2,577 654.5,584.5C659.7,591.8 667.4,596.4 676.5,596.4'
     'C699.3,596.4 708,577.75 708,557.5C708,539.1 700.6,517.25 678.5,517.25C654.3,517.25 647.1,539 647.1,557.4Z')


def disc(x, y, r):
    return f'M{x - r:.2f},{y:.2f}a{r},{r} 0 1,0 {2 * r},0a{r},{r} 0 1,0 {-2 * r},0Z'


WORD, DOT = F + A + I + disc(578, 455.3, 21.05) + D, disc(788.8, 600.7, 26.7)
MIDDLE = 556.7  # of the mark, from the F to the dot


def written(text, size, cx, cy):
    """The outline of an Arabic word around (cx, cy), and its width."""
    face = hb.Face(hb.Blob.from_file_path(FONT))
    line = hb.Buffer()
    line.add_str(text)
    line.guess_segment_properties()
    hb.shape(hb.Font(face), line)
    font = TTFont(FONT)
    glyphs, order, k = font.getGlyphSet(), font.getGlyphOrder(), size / face.upem

    def run(pen, matrix):
        x = 0
        for info, at in zip(line.glyph_infos, line.glyph_positions):
            glyphs[order[info.codepoint]].draw(TransformPen(pen, matrix(x + at.x_offset, at.y_offset)))
            x += at.x_advance

    bounds = BoundsPen(glyphs)
    run(bounds, lambda x, y: (1, 0, 0, 1, x, y))
    x0, y0, x1, y1 = bounds.bounds
    # The letters of a word overlap where they join; here they become one shape.
    joined = pathops.Path()
    run(joined.getPen(glyphSet=glyphs), lambda x, y: (k, 0, 0, -k, cx + (x - (x0 + x1) / 2) * k, cy + ((y0 + y1) / 2 - y) * k))
    joined.simplify(fix_winding=True, keep_starting_points=False)
    pen = SVGPathPen(None, ntos=lambda v: f'{v:.1f}'.rstrip('0').rstrip('.'))
    joined.draw(pen)
    return pen.getCommands(), (x1 - x0) * k


def rounded(x, y, w, h):
    r = h / 2
    return f'M{x + r:.1f},{y:.1f}H{x + w - r:.1f}a{r},{r} 0 0,1 0,{h}H{x + r:.1f}a{r},{r} 0 0,1 0,{-h}Z'


def sign(role):
    """The shapes of one app's mark: (path, fill, stroke width), around (MIDDLE, 540)."""
    up = 0 if role == 'rider' else -56
    word, dot = ((shift(p, up)) for p in (WORD, DOT))
    parts = [(word, WHITE, 0), (dot, ORANGE, 0)]
    if role == 'rider':
        return parts, word + dot
    text, ground = ('كابتن', ORANGE) if role == 'captain' else ('الإدارة', WHITE)
    size, tall, middle, icon = 74, 108, 692, 32
    width = written(text, size, 0, 0)[1]
    whole = 40 + width + 18 + 2 * icon + 36
    left = MIDDLE - whole / 2
    letters = written(text, size, left + 40 + width / 2, middle)[0]
    pill = rounded(left, middle - tall / 2, whole, tall)
    x = left + whole - 36 - icon
    parts += [(pill, ground, 0), (letters, BLACK, 0)]
    if role == 'captain':
        spokes = ''.join(
            f'M{x:.1f},{middle}L{x + icon * .85 * math.cos(math.radians(a)):.1f},'
            f'{middle + icon * .85 * math.sin(math.radians(a)):.1f}' for a in (90, 195, 345))
        parts += [(disc(x, middle, round(icon * .88, 1)) + spokes, None, icon * .24), (disc(x, middle, icon * .3), BLACK, 0)]
    else:
        r = icon
        parts.append((f'M{x:.1f},{middle - r}L{x + r * .85:.1f},{middle - r * .62:.1f}V{middle}'
                      f'C{x + r * .85:.1f},{middle + r * .5:.1f} {x + r * .45:.1f},{middle + r * .85:.1f} {x:.1f},{middle + r}'
                      f'C{x - r * .45:.1f},{middle + r * .85:.1f} {x - r * .85:.1f},{middle + r * .5:.1f} {x - r * .85:.1f},{middle}'
                      f'V{middle - r * .62:.1f}Z', BLACK, 0))
    small = written(text, size, MIDDLE, middle)
    return parts, word + dot + rounded(MIDDLE - small[1] / 2 - 40, middle - tall / 2, small[1] + 80, tall) + small[0]


def shift(path, dy):
    """Moves a path of absolute M, H, V, C, Z (and relative arcs) down by dy."""
    if not dy:
        return path
    out = []
    for command, rest in re.findall('([A-Za-z])([^A-Za-z]*)', path):
        n = [float(v) for v in re.findall(r'-?[\d.]+', rest)]
        if command == 'V':
            n = [v + dy for v in n]
        elif command in 'MCL':
            n = [v + dy if i % 2 else v for i, v in enumerate(n)]
        else:
            out.append(command + rest)
            continue
        out.append(command + ' '.join(f'{v:.2f}'.rstrip('0').rstrip('.') for v in n))
    return ''.join(out)


def svg(role, box, ground=BLACK, radius=0, letters=WHITE):
    x, y, w, h = box
    body = f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{radius}" fill="{ground}"/>' if ground else ''
    for path, fill, line in sign(role)[0]:
        if fill:
            body += f'<path fill-rule="evenodd" fill="{letters if fill == WHITE and path == sign(role)[0][0][0] else fill}" d="{path}"/>'
        else:
            body += f'<path fill="none" stroke="{BLACK}" stroke-width="{line:.1f}" d="{path}"/>'
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{x} {y} {w} {h}">{body}</svg>\n'


def picture(drawing, width, height=None):
    raw = resvg_py.svg_to_bytes(svg_string=drawing, width=width, height=height or width)
    return Image.open(io.BytesIO(bytes(raw))).convert('RGBA')


def vector(paths, scale, size=108, middle=(MIDDLE, 540)):
    """An Android vector with the mark in the middle of a square."""
    out = [f'<vector xmlns:android="http://schemas.android.com/apk/res/android"\n    android:width="{size}dp"\n'
           f'    android:height="{size}dp"\n    android:viewportWidth="{size}"\n    android:viewportHeight="{size}">\n'
           f'    <group\n        android:scaleX="{scale:.5f}"\n        android:scaleY="{scale:.5f}"\n'
           f'        android:translateX="{size / 2 - middle[0] * scale:.3f}"\n'
           f'        android:translateY="{size / 2 - middle[1] * scale:.3f}">']
    for path, fill, line in paths:
        look = (f'            android:fillColor="{fill}"\n            android:fillType="evenOdd"' if fill else
                f'            android:strokeColor="{BLACK}"\n            android:strokeWidth="{line:.1f}"')
        out.append(f'        <path\n{look}\n            android:pathData="{path}" />')
    return '<?xml version="1.0" encoding="utf-8"?>\n' + '\n'.join(out) + '\n    </group>\n</vector>\n'


def write(path, text):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding='utf-8')


def main():
    tile = (181, 181, 718, 718)
    for role, name in NAMES.items():
        # The rider's stands exactly where the owner's picture has it; the others are centred.
        box = tile if role == 'rider' else (MIDDLE - 359, 181, 718, 718)
        shapes, plain = sign(role)
        write(f'docs/design/brand/faid-{role}.svg', svg(role, box, radius=165))

        android = f'apps/{role}/android/app/src/main/res'
        for density, px in dict(mdpi=48, hdpi=72, xhdpi=96, xxhdpi=144, xxxhdpi=192).items():
            picture(svg(role, box, radius=165), px).save(f'{android}/mipmap-{density}/ic_launcher.png', optimize=True)
        scale = (58 if role == 'rider' else 54) / 517.5
        write(f'{android}/drawable/ic_launcher_foreground.xml', vector(shapes, scale))
        write(f'{android}/drawable/ic_launcher_monochrome.xml', vector([(plain, WHITE, 0)], scale))
        write(f'{android}/mipmap-anydpi-v26/ic_launcher.xml',
              '<?xml version="1.0" encoding="utf-8"?>\n<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
              '    <background android:drawable="@color/faid_black" />\n'
              '    <foreground android:drawable="@drawable/ic_launcher_foreground" />\n'
              '    <monochrome android:drawable="@drawable/ic_launcher_monochrome" />\n</adaptive-icon>\n')
        # The first letter and the dot, for the row of small signs at the top of a phone.
        write(f'{android}/drawable/ic_notice.xml', vector([(F + disc(452, 600.7, 26.7), WHITE, 0)], 18 / 182, 24, (388.5, 536)))

        ios = Path(f'apps/{role}/ios/Runner/Assets.xcassets')
        for entry in json.loads((ios / 'AppIcon.appiconset/Contents.json').read_text())['images']:
            px = round(float(entry['size'].split('x')[0]) * float(entry['scale'][0]))
            picture(svg(role, box), px).convert('RGB').save(ios / 'AppIcon.appiconset' / entry['filename'], optimize=True)
        high, middle = (260, 531) if role == 'rider' else (460, 562)
        opening = svg(role, (MIDDLE - 310, middle - high / 2, 620, high), ground=None)
        for times, suffix in ((1, ''), (2, '@2x'), (3, '@3x')):
            picture(opening, 248 * times, round(248 * high / 620) * times).save(
                ios / f'LaunchImage.imageset/LaunchImage{suffix}.png', optimize=True)

        web = Path(f'apps/{role}/web')
        for px in (192, 512):
            picture(svg(role, box, radius=165), px).save(web / f'icons/Icon-{px}.png', optimize=True)
            picture(svg(role, (box[0] - 70, 111, 858, 858)), px).save(web / f'icons/Icon-maskable-{px}.png', optimize=True)
        notice = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="238.5 386 300 300"><rect x="238.5" y="386" width="300" height="300" rx="68" fill="#000"/><path fill="#fff" d="{F}"/><path fill="{ORANGE}" d="{disc(452, 600.7, 26.7)}"/></svg>'
        picture(notice, 64).save(web / 'favicon.png', optimize=True)


if __name__ == '__main__':
    main()
