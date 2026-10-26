"""Compose stage 02 review boards from completed transparent Blender renders.

Only prepares presentation boards; does not alter source images or model data.
Requires Pillow. Run after all expected rendered PNGs have been written:
  python ArtSource/Summons/Guoba-v2/scripts/compose_review.py
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps

SCRIPT = Path(__file__).resolve()
ROOT = SCRIPT.parents[4]
DEFAULT_OUT = ROOT / 'Artifacts/Summons/Guoba-v2/Stage01-02'
REFERENCE = SCRIPT.parent.parent / 'references/originals/01_seated_color.png'
VIEWS = [('front', 'FRONT'), ('side', 'SIDE'), ('back', 'BACK'), ('three_quarter', 'THREE-QUARTER')]
BG = '#111b2a'
PANEL = '#1b2b40'
FG = '#edf2f8'
MUTED = '#b7c7da'
GOLD = '#f7c764'
BLUE = '#83d7ea'


def font(size, bold=False):
    path = Path('C:/Windows/Fonts') / ('segoeuib.ttf' if bold else 'segoeui.ttf')
    return ImageFont.truetype(str(path), size) if path.exists() else ImageFont.load_default()


def wrapped(draw, text, pos, max_width, size=28, color=FG, bold=False, leading=9):
    x, y = pos
    f = font(size, bold)
    line = ''
    for word in text.split():
        test = f'{line} {word}'.strip()
        if line and draw.textbbox((0, 0), test, font=f)[2] > max_width:
            draw.text((x, y), line, font=f, fill=color)
            y += size+leading
            line = word
        else:
            line = test
    if line:
        draw.text((x, y), line, font=f, fill=color)
        y += size+leading
    return y


def header(board, title, subtitle):
    d = ImageDraw.Draw(board)
    d.text((64, 30), 'GUOBA  /  STAGES 01-02  /  CLAY REVIEW', fill=GOLD, font=font(25, True))
    d.text((60, 76), title, fill=FG, font=font(57, True))
    wrapped(d, subtitle, (64, 155), board.width-128, size=28, color=MUTED)


def footer(board, text):
    d = ImageDraw.Draw(board)
    d.line((64, board.height-70, board.width-64, board.height-70), fill='#34465e', width=2)
    wrapped(d, text, (64, board.height-53), board.width-128, size=22, color=MUTED, leading=4)


def transparent_bounds(im):
    """Crop clear margins, keeping character proportions unchanged."""
    im = im.convert('RGBA')
    alpha = im.getchannel('A')
    if alpha.getextrema()[0] < 255:
        box = alpha.point(lambda x: 255 if x > 6 else 0).getbbox()
    else:
        # Input references have a black backdrop; this only determines the bbox.
        rgb = im.convert('RGB')
        black = Image.new('RGB', im.size, (0, 0, 0))
        diff = ImageChops.difference(rgb, black).convert('L')
        box = diff.point(lambda x: 255 if x > 18 else 0).getbbox()
    if box is None:
        raise ValueError('Input image has no visible content.')
    return im.crop(box)


def paste_fit(board, im, box, *, crop=True, pad=28, background=PANEL):
    x, y, w, h = box
    ImageDraw.Draw(board).rounded_rectangle((x, y, x+w, y+h), radius=18, fill=background)
    subject = transparent_bounds(im) if crop else im.convert('RGBA')
    subject = ImageOps.contain(subject, (w-2*pad, h-2*pad), Image.Resampling.LANCZOS)
    px = x+(w-subject.width)//2
    py = y+(h-subject.height)//2
    board.paste(subject, (px, py), subject)


def make_review(renders, output):
    board = Image.new('RGB', (2800, 2190), BG)
    header(board, 'Editable blockout: shape before detail', 'Front, side, back and three-quarter views. Neutral construction and seated reference poses use the same configurable model.')
    d = ImageDraw.Draw(board)
    d.text((64, 245), 'NEUTRAL CONSTRUCTION', fill=GOLD, font=font(34, True))
    wrapped(d, 'Standing arrangement is provisional: the supplied turnaround is fanart. Use the seated pose for the in-game silhouette target.', (64, 298), 2660, size=27, color=MUTED)
    for row, pose in enumerate(('neutral', 'seated')):
        start_y = 365 if row == 0 else 1280
        for col, (file_view, label) in enumerate(VIEWS):
            x = 64 + col*675
            d.text((x, start_y), label, fill=GOLD if row == 0 else BLUE, font=font(27, True))
            with Image.open(renders/f'{pose}_{file_view}_clay.png') as im:
                paste_fit(board, im, (x, start_y+52, 635, 690), pad=25)
    d.text((64, 1140), 'SEATED REFERENCE POSE', fill=BLUE, font=font(34, True))
    wrapped(d, 'Review the rounded head, compact belly, forward spread feet, paw clearance, and separate chili held at the chest.', (64, 1193), 2660, size=27, color=MUTED)
    wrapped(d, 'Views are framed independently for inspection; use the Blender file for shared-scale spatial comparisons.', (64, 2050), 2650, size=27, color=MUTED)
    footer(board, 'Stage 02 clay blockout only. Final textures, production shader, detailed sculpting, rig and animation are later stages.')
    target = output/'02_clay_blockout_review.png'
    board.save(target)
    return target


def make_comparison(renders, output, source):
    board = Image.new('RGB', (2800, 2000), BG)
    header(board, 'Seated pose and silhouette comparison', 'Source reference and clay blockout are displayed at equal character bounding-box height. Each image retains its own aspect ratio.')
    d = ImageDraw.Draw(board)
    d.text((64, 255), 'SUPPLIED COLOR REFERENCE', fill=GOLD, font=font(33, True))
    d.text((1460, 255), 'CONFIGURABLE CLAY BLOCKOUT', fill=BLUE, font=font(33, True))
    left = (64, 320, 1276, 1280)
    right = (1460, 320, 1276, 1280)
    # Equal height, not equal width. Choose a common scale that fits both cards.
    with Image.open(source) as src, Image.open(renders/'seated_reference_clay.png') as clay:
        subjects = [transparent_bounds(src), transparent_bounds(clay)]
    max_width, max_height = left[2]-64, left[3]-64
    height = min(max_height, *(int(max_width*im.height/im.width) for im in subjects))
    for subject, box in zip(subjects, (left, right)):
        x, y, w, h = box
        d.rounded_rectangle((x, y, x+w, y+h), 18, fill='#080e17')
        scaled = subject.resize((round(subject.width*height/subject.height), height), Image.Resampling.LANCZOS)
        board.paste(scaled, (x+(w-scaled.width)//2, y+(h-height)//2), scaled)
    y = wrapped(d, 'CAMERA AND POSE APPROXIMATION', (64, 1660), 2660, size=33, color=GOLD, bold=True)
    wrapped(d, 'This is a proportion and silhouette check, not a pixel-perfect registration. Camera lens, elevation, head angle and limb pose are estimated from a single supplied view. Color markings are intentionally absent from the clay stage.', (64, y+16), 2660, size=29, color=MUTED)
    footer(board, 'Check head/ear volume, muzzle projection, belly fullness, feet and hand/chili contact. Appearance development follows shape review.')
    target = output/'03_seated_reference_comparison.png'
    board.save(target)
    return target


def validate_render_generation(expected_renders, render_dir, manifest_override=None, validation_override=None):
    """Refuse a board assembled from views generated by different configurations.

    The builder writes both metadata files in the artifact directory, adjacent
    to Renders. Older standalone image sets without either file remain usable.
    Once either metadata file exists, both are required and checked strictly.
    """
    manifest_path = manifest_override or render_dir.parent/'render_manifest.json'
    validation_path = validation_override or render_dir.parent/'blockout_validation.json'
    if not manifest_path.exists() and not validation_path.exists():
        return {'status': 'untracked_image_set', 'config_sha256': None}
    missing = [str(p) for p in (manifest_path, validation_path) if not p.is_file()]
    if missing:
        raise FileNotFoundError('Render provenance is incomplete; wait for the builder to finish:\n'+'\n'.join(missing))
    manifest = json.loads(manifest_path.read_text(encoding='utf-8'))
    validation = json.loads(validation_path.read_text(encoding='utf-8'))
    config_hash = validation.get('config_sha256')
    if not isinstance(config_hash, str) or len(config_hash) != 64:
        raise ValueError(f'Validation has no valid config_sha256: {validation_path}')
    stale = []
    for path in expected_renders:
        record = manifest.get(path.name)
        actual_hash = record.get('config_sha256') if isinstance(record, dict) else None
        if actual_hash != config_hash:
            stale.append(f'{path.name}: {actual_hash or "missing manifest entry"}')
    if stale:
        raise ValueError('Refusing mixed or stale render views. Expected configuration '+config_hash+'\n'+'\n'.join(stale))
    return {'status': 'all_views_match_validation', 'config_sha256': config_hash, 'checked_views': len(expected_renders), 'manifest': str(manifest_path), 'validation': str(validation_path)}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--render-dir', type=Path, default=DEFAULT_OUT/'Renders')
    p.add_argument('--out-dir', type=Path, default=DEFAULT_OUT)
    p.add_argument('--reference', type=Path, default=REFERENCE)
    p.add_argument('--render-manifest', type=Path, default=None)
    p.add_argument('--validation', type=Path, default=None)
    args = p.parse_args()
    expected_renders = [args.render_dir/f'{pose}_{view}_clay.png' for pose in ('neutral', 'seated') for view, _ in VIEWS]
    expected_renders += [args.render_dir/'seated_reference_clay.png']
    expected = expected_renders+[args.reference]
    missing = [str(path) for path in expected if not path.is_file()]
    if missing:
        raise FileNotFoundError('Render completion required before composition:\n'+'\n'.join(missing))
    provenance = validate_render_generation(expected_renders, args.render_dir, args.render_manifest, args.validation)
    args.out_dir.mkdir(parents=True, exist_ok=True)
    outputs = [make_review(args.render_dir, args.out_dir), make_comparison(args.render_dir, args.out_dir, args.reference)]
    print(json.dumps({'review_boards': [str(path) for path in outputs], 'provenance': provenance}, indent=2))


if __name__ == '__main__':
    main()
