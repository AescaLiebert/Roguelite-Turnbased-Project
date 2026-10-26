"""Prepare Guoba stage 01 references without modifying the Unity project.

Requires Python 3.10+, Pillow and OpenCV. Copies supplied source files verbatim,
extracts timestamp-selected frames, writes annotated reference boards, a source
manifest and an evidence/uncertainty bible. No image generation is used.

Usage:
  python ArtSource/Summons/Guoba-v2/references/prepare_references.py
Optional --source-* arguments override first-run external source locations.
On later runs, missing external originals fall back to preserved local copies.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
from pathlib import Path

import cv2
from PIL import Image, ImageDraw, ImageFont, ImageOps

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
OUT = ROOT / 'Artifacts/Summons/Guoba-v2/Stage01-02/References'
ORIGINALS = HERE / 'originals'
FRAMES = OUT / 'frames'
BG = '#101a29'
PANEL = '#1b2a3e'
FG = '#e8eff6'
MUTED = '#b7c6d7'
GOLD = '#f7c764'
BLUE = '#83d7ea'

SOURCES = {
    'seated_color': ('C:/Users/Apricha/AppData/Local/Temp/codex-clipboard-bae8eb37-4bcb-4f35-9709-49553858c05e.png', '01_seated_color.png'),
    'fanart_turnaround': ('C:/Users/Apricha/AppData/Local/Temp/codex-clipboard-36ffccb6-dc81-4816-b75d-3855ee722f1c.png', '02_fanart_turnaround.png'),
    'gameplay_clip': ('E:/Drive_E_Download/ScreenRecording_10-23-2569 02-07-28_1 (1).mov', '03_gameplay_clip.mov'),
}

# Timestamps are locations in this supplied recording, not original game frames.
MOMENTS = [
    {'t': 0.40, 'id': '00_context', 'label': 'Scene context', 'note': 'Before summon; camera and scale context.', 'crop': None},
    {'t': 1.65, 'id': '01_summon', 'label': 'Summon / airborne', 'note': 'Tilted body; feet raised; white swirl overlaps silhouette.', 'crop': [70, 130, 290, 430]},
    {'t': 2.05, 'id': '02_settle', 'label': 'Landing / settle', 'note': 'Ground contact and belly compression partly obscured.', 'crop': [65, 260, 260, 480]},
    {'t': 2.65, 'id': '03_anticipation', 'label': 'Attack anticipation', 'note': 'Seated readiness; attention marker; lower feet cropped.', 'crop': [100, 280, 275, 480]},
    {'t': 3.25, 'id': '04_breath', 'label': 'Fire breath', 'note': 'Torso leans into breath; fire obscures mouth boundary.', 'crop': [125, 235, 310, 470]},
    {'t': 3.85, 'id': '05_recovery', 'label': 'Recovery / seated rest', 'note': 'Feet forward, belly rounded; chili across chest.', 'crop': [145, 285, 315, 475]},
    {'t': 8.50, 'id': '06_late_rest', 'label': 'Late seated rest', 'note': 'Useful silhouette; limited pixel detail and perspective.', 'crop': [175, 275, 330, 465]},
    {'t': 9.10, 'id': '07_despawn', 'label': 'Disappearance', 'note': 'White swirl; character silhouette becomes unavailable.', 'crop': [175, 240, 395, 470]},
]

RATIOS = [
    {'parameter': 'head_width / torso_width', 'start': 1.06, 'range': [1.00, 1.12], 'definition': 'Widest head excluding ears / torso excluding arms; neutral shape.', 'confidence': 'medium', 'adjust': 'Match seated cheek-to-belly silhouette; do not use perspective width as orthographic truth.'},
    {'parameter': 'head_height / torso_height', 'start': 0.90, 'range': [0.82, 0.98], 'definition': 'Head chin-to-crown excluding ears / shoulder-to-hip torso.', 'confidence': 'low-medium', 'adjust': 'Compare standing clay only to provisional fanart; prioritize seated camera match.'},
    {'parameter': 'head_depth / head_width', 'start': 0.78, 'range': [0.70, 0.86], 'definition': 'Head front-to-back depth excluding muzzle / head width.', 'confidence': 'low', 'adjust': 'Keep rounded three-quarter cheek volume; side fanart is not authoritative.'},
    {'parameter': 'ear_diameter / head_width', 'start': 0.29, 'range': [0.27, 0.32], 'definition': 'Visible rounded outer ear diameter / head width.', 'confidence': 'medium', 'adjust': 'Compare circular silhouette and ear gaps in front and three-quarter views.'},
    {'parameter': 'muzzle_width / head_width', 'start': 0.39, 'range': [0.36, 0.42], 'definition': 'Cream muzzle projected width / head width.', 'confidence': 'medium', 'adjust': 'Muzzle must read as a short broad protrusion; avoid long snout.'},
    {'parameter': 'muzzle_projection / head_width', 'start': 0.11, 'range': [0.08, 0.15], 'definition': 'Muzzle protrusion beyond head front surface / head width.', 'confidence': 'low', 'adjust': 'Use three-quarter seated ref to avoid a flat decal or long projecting snout.'},
    {'parameter': 'foot_length / head_width', 'start': 0.46, 'range': [0.40, 0.52], 'definition': 'Heel-to-toe foot length / head width; not screen height of foreshortened sole.', 'confidence': 'low-medium', 'adjust': 'Seated soles should read clearly, with feet spread forward and no belly intersection.'},
    {'parameter': 'chili_length / head_width', 'start': 1.30, 'range': [1.20, 1.42], 'definition': 'Curved prop total end-to-end span / head width.', 'confidence': 'medium', 'adjust': 'Match seated chest-crossing span and pointed red tip; check hand contact.'},
]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open('rb') as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b''):
            h.update(chunk)
    return h.hexdigest()


def font(size: int, bold: bool = False):
    name = 'segoeuib.ttf' if bold else 'segoeui.ttf'
    path = Path('C:/Windows/Fonts') / name
    return ImageFont.truetype(str(path), size) if path.exists() else ImageFont.load_default()


def wrapped(draw, text, xy, width, size=28, fill=FG, bold=False, spacing=9):
    f = font(size, bold)
    x, y = xy
    line = ''
    for word in text.split():
        trial = f'{line} {word}'.strip()
        if line and draw.textbbox((0, 0), trial, font=f)[2] > width:
            draw.text((x, y), line, font=f, fill=fill)
            y += size + spacing
            line = word
        else:
            line = trial
    if line:
        draw.text((x, y), line, font=f, fill=fill)
        y += size + spacing
    return y


def fit(board, im, box, background=PANEL):
    x, y, w, h = box
    draw = ImageDraw.Draw(board)
    draw.rounded_rectangle((x, y, x+w, y+h), 16, fill=background)
    # All reference images retain their source aspect ratio; never stretch.
    resized = ImageOps.contain(im.convert('RGB'), (w-24, h-24), Image.Resampling.LANCZOS)
    board.paste(resized, (x + (w-resized.width)//2, y + (h-resized.height)//2))


def header(board, eyebrow, title, subtitle):
    d = ImageDraw.Draw(board)
    d.text((64, 32), eyebrow, fill=GOLD, font=font(25, True))
    d.text((60, 77), title, fill=FG, font=font(58, True))
    wrapped(d, subtitle, (64, 158), board.width-128, size=28, fill=MUTED)


def footer(board, label):
    d = ImageDraw.Draw(board)
    d.line((64, board.height-60, board.width-64, board.height-60), fill='#34465e', width=2)
    d.text((64, board.height-46), label, fill=MUTED, font=font(20))


def preserve_sources(args):
    records = []
    paths = {}
    for key, (external, local_name) in SOURCES.items():
        source = Path(getattr(args, 'source_' + key) or external)
        local = ORIGINALS / local_name
        if source.exists():
            if source.resolve() != local.resolve():
                shutil.copy2(source, local)
        elif not local.exists():
            raise FileNotFoundError(f'No external or preserved source for {key}: {source}')
        paths[key] = local
        entry = {'id': key, 'external_source_path': str(source), 'preserved_path': local.relative_to(ROOT).as_posix(), 'bytes': local.stat().st_size, 'sha256': sha256(local)}
        if local.suffix.lower() == '.png':
            with Image.open(local) as im:
                entry.update({'width': im.width, 'height': im.height, 'mode': im.mode})
        records.append(entry)
    return paths, records


def extract_video(path):
    cap = cv2.VideoCapture(str(path))
    if not cap.isOpened():
        raise RuntimeError(f'Cannot decode {path}')
    fps = cap.get(cv2.CAP_PROP_FPS)
    count = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    meta = {'width': int(cap.get(cv2.CAP_PROP_FRAME_WIDTH)), 'height': int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT)), 'reported_average_fps': fps, 'reported_frame_count': count, 'nominal_duration_seconds': count/fps, 'timing_note': 'OpenCV timestamp seeking. Reported average rate is metadata; does not establish original game animation frame rate.'}
    extracted = []
    for moment in MOMENTS:
        cap.set(cv2.CAP_PROP_POS_MSEC, moment['t'] * 1000)
        ok, frame = cap.read()
        if not ok:
            raise RuntimeError(f'No frame at {moment["t"]}')
        im = Image.fromarray(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
        file = FRAMES / f'{moment["id"]}_{moment["t"]:05.2f}s.png'
        im.save(file)
        record = dict(moment)
        record.update({'requested_timestamp_seconds': moment['t'], 'decoder_reported_timestamp_seconds': cap.get(cv2.CAP_PROP_POS_MSEC)/1000, 'decoder_next_frame_index': int(cap.get(cv2.CAP_PROP_POS_FRAMES)), 'path': file.relative_to(ROOT).as_posix(), 'sha256': sha256(file)})
        if moment['crop']:
            cropfile = FRAMES / f'{moment["id"]}_{moment["t"]:05.2f}s_detail.png'
            im.crop(moment['crop']).save(cropfile)
            record['detail_path'] = cropfile.relative_to(ROOT).as_posix()
        record['_image'] = im
        extracted.append(record)
    cap.release()
    return meta, extracted


def identity_board(paths):
    board = Image.new('RGB', (2800, 1900), BG)
    header(board, 'GUOBA  /  STAGE 01  /  REFERENCE PRIORITY', 'Identity, shape and evidence', 'Use the recording for pose and movement, the seated image for readable features, and the labeled fanart only as a provisional turnaround.')
    d = ImageDraw.Draw(board)
    d.text((64, 240), 'A  SUPPLIED SEATED COLOR REFERENCE', fill=GOLD, font=font(30, True))
    d.text((1125, 240), 'B  FANART TURNAROUND  /  PROVISIONAL', fill=BLUE, font=font(30, True))
    fit(board, Image.open(paths['seated_color']), (64, 300, 980, 1090), '#080c13')
    fit(board, Image.open(paths['fanart_turnaround']), (1125, 300, 1611, 1090), '#343639')
    y = wrapped(d, 'Recognizable features', (64, 1430), 980, size=33, fill=GOLD, bold=True)
    y = wrapped(d, 'Rounded honey-gold head, circular ears, broad cream muzzle, dark eye mask, pale eyes, cream belly and oversized forward-facing paws.', (64, y+8), 980, size=29)
    wrapped(d, 'The long red object is a curved chili pepper with a green stem. Model it as a separate prop held at the chest.', (64, y+22), 980, size=29, fill=MUTED)
    y = wrapped(d, 'Use with care', (1125, 1430), 1550, size=33, fill=BLUE, bold=True)
    y = wrapped(d, 'The standing front/side/back views help propose hidden volume and markings. The image itself says "Guoba (Fanart)". Its body length, side star, back symbol and exact tail construction are not confirmed by this short clip.', (1125, y+8), 1550, size=29)
    wrapped(d, 'Judge matching poses and camera angles. A seated in-game silhouette is the primary acceptance target for this blockout.', (1125, y+22), 1550, size=29, fill=MUTED)
    footer(board, 'Supplied sources preserved verbatim. Source color is affected by lighting, compression and display; palette values are deferred.')
    board.save(OUT / '01_identity_and_source_priority.png')


def timeline_board(extracted):
    board = Image.new('RGB', (2800, 1650), BG)
    header(board, 'GUOBA  /  STAGE 01  /  RECORDING TIMELINE', 'Summon, attack and disappearance', 'Timestamps refer to this supplied 9.39-second recording. These are sampled observations, not measured original game animation frame counts.')
    d = ImageDraw.Draw(board)
    for i, rec in enumerate(extracted):
        x = 64 + (i % 4)*675
        y = 270 + (i // 4)*640
        d.text((x, y), f'{rec["t"]:.2f}s  {rec["label"]}', fill=GOLD if i < 4 else BLUE, font=font(27, True))
        fit(board, rec['_image'], (x, y+52, 635, 445))
        wrapped(d, rec['note'], (x, y+515), 635, size=25, fill=MUTED, spacing=7)
    footer(board, 'Full-frame samples preserve context. Effects obscure parts of the character; consult the separate detail board and original recording.')
    board.save(OUT / '02_recording_timeline.png')


def pose_board(extracted):
    board = Image.new('RGB', (2800, 1830), BG)
    header(board, 'GUOBA  /  STAGE 01  /  POSE EVIDENCE', 'Silhouette and contact checkpoints', 'Crops below are enlarged from the recording without adding detail. Source clip: 692 x 480 pixels; do not infer precise anatomy from pixel edges.')
    d = ImageDraw.Draw(board)
    wanted = [extracted[i] for i in [1, 2, 3, 4, 5, 6]]
    for i, rec in enumerate(wanted):
        x = 64 + (i % 3)*900
        y = 270 + (i // 3)*650
        d.text((x, y), f'{rec["t"]:.2f}s  {rec["label"]}', fill=GOLD, font=font(30, True))
        fit(board, rec['_image'].crop(rec['crop']), (x, y+55, 825, 475))
        wrapped(d, rec['note'], (x, y+550), 825, size=25, fill=MUTED)
    wrapped(d, 'Blockout acceptance: keep a wide rounded head, forward spread soles, compact seated belly and two-hand chili contact. A neutral standing construction view supports editing but is not the clip-matching target.', (64, 1615), 2660, size=30)
    footer(board, 'Animation timing, rig construction, mouth interior, shader matching and effects remain later stages.')
    board.save(OUT / '03_pose_and_silhouette_details.png')


def write_bible(meta, records):
    rows = '\n'.join(f'| `{r["parameter"]}` | {r["start"]:.2f} | {r["range"][0]:.2f}–{r["range"][1]:.2f} | {r["confidence"]} | {r["definition"]} {r["adjust"]} |' for r in RATIOS)
    text = f'''# Guoba reference bible — stages 01–02

This package establishes evidence and an adjustable clay blockout. It does not claim access to an original production mesh, model sheet, shader, or animation data. User approval covers reference preparation and blockout only. Texture, shader, detailed sculpt, rig, animation, VFX and Unity scene changes are later work.

## Source priority

1. **Supplied gameplay recording:** primary evidence for seated posture, relative visible proportions, summon/attack silhouettes, contact and broad motion sequence. The camera moves; effects, UI and low character pixel coverage limit measurement.
2. **Supplied seated color reference:** useful close reading of facial mask, circular ears, broad muzzle, cheek color, forward-facing sole markings, and the curved chili. Treat its exact pixel colors and provenance as unverified.
3. **Labeled fanart turnaround:** secondary shape hypothesis for standing front, side and back. Its own title says "Guoba (Fanart)". Standing proportions and hidden markings are provisional.

The chili is a separate curved pepper with green stem and red pointed tip, held across the chest. It is not a scarf. Its exact surface construction and curvature are not established by the clip alone.

## Files and reproducibility

- `originals/01_seated_color.png`, `02_fanart_turnaround.png`, `03_gameplay_clip.mov`: byte-for-byte copies of supplied files.
- `prepare_references.py`: rerunnable source preservation, timestamp extraction, boards and this document.
- `manifest.json`: source SHA-256 hashes, dimensions, clip metadata, timestamp observations, estimated ratio controls, outputs and output hashes.
- Boards and extracted full frames/crops are in `Artifacts/Summons/Guoba-v2/Stage01-02/References`.

Run from the project root with a Python that has Pillow and OpenCV:

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/references/prepare_references.py'
```

On rerun, preserved copies are used if the original external paths are unavailable. Optional `--source-seated-color`, `--source-fanart-turnaround`, `--source-gameplay-clip` allow explicit replacement inputs. Replacement sources change the manifest hashes. Preserve old source packages before deliberately replacing them.

## Clearly observed visual landmarks

- A wide rounded golden head, narrowing toward the short neck/shoulder transition; two rounded raised ears with darker inner areas.
- Short broad cream muzzle; dark connected eye-mask shapes; pale eyes; a lighter forehead marking. Small dark marks above the eyes are visible in the close reference.
- Orange cheek areas with a soft painted transition; they describe color more than surface relief.
- Rounded cream belly framed by golden torso; compact limbs, dark distal markings and cream edges.
- Large forward-facing soles in the seated pose, with contrasting paw-pad motifs.
- Chili crosses the front of the upper torso. Both hands should meet its underside/front region when seated.
- Summon includes an airborne body tilt and feet lifted forward; attack includes a lean and mouth region directed toward the fire.

These are visual observations, not a proposed final topology, texture allocation or shader implementation.

## Initial normalized shape controls

The following values are **art-direction starting estimates**, not measured original model proportions. Ratios mix a close three-quarter reference with a provisional fanart standing view. They are intentionally adjustable and require view-matched clay validation. Linear ratios refer to object-space spans defined below; do not directly convert perspective pixels into geometry.

| Control | Start | Explore range | Confidence | Definition and adjustment criterion |
|---|---:|---:|---|---|
{rows}

The model's neutral construction height is arbitrary; a consistent working unit can be chosen in the blockout config. All estimates must scale together. Do not treat 1.5 million triangles as a target density: it is the hard ceiling for each evaluated character version, including prop and any geometry-based outline.

## Recording observations

Reported metadata: {meta['width']} x {meta['height']} pixels; {meta['reported_frame_count']} decoded frames; reported average {meta['reported_average_fps']:.6f} fps; nominal duration {meta['nominal_duration_seconds']:.3f} seconds. Average rate and screen-recording timestamps do not establish original game animation timing.

| Recording timestamp | Observed state | Modeling implication / limitation |
|---:|---|---|
| 0.40 s | Before summon; Xiangling and scene context | Environment perspective only; no Guoba measurement. |
| 1.65 s | Airborne Guoba in white swirl | Head/body relationship and raised soles; effects obscure contour. |
| 2.05 s | Groundward landing/settle in swirl | A compression/contact hypothesis, not a clean anatomy frame. |
| 2.65 s | Seated attention/anticipation; marker above head | Chili position and seated torso; soles partly off-screen. |
| 3.25 s | Fire breath and forward lean | Preserve head/muzzle direction and belly readability; fire obscures mouth. |
| 3.85 s | Seated recovery/rest | Best early stable pose for forward feet and compact silhouette. |
| 8.50 s | Late seated rest | Additional silhouette comparison at smaller screen size. |
| 9.10 s | White disappearance swirl | Character contour unavailable; VFX is later work. |

Sample names describe what is visible near those timestamps. They do not claim exact animation event boundaries, durations, keyframes or loop counts.

## Pose requirements for the blockout

**Neutral construction view:** symmetric editable volumes, arms relaxed away from body, readable head/body boundary. Standing arrangement is useful for construction and comparison with the fanart; it is provisional.

**Seated reference pose:** compact belly, forward-spread feet with soles visible, arms bent toward the chest, chili held across the upper belly. Test foot/belly clearance and hand/prop contact in front, side and three-quarter views.

**Later deformation planning only:** keep enough separation and future topology space for belly squash, shoulder lift, torso lean, muzzle/mouth opening, ear and tail response. Do not add a rig or animation in stages 01–02.

## Uncertainty register

| Topic | Confidence | Current decision | How to resolve |
|---|---|---|---|
| Seated silhouette and chili identity | High | Use recording and supplied close image | Match 3.85 s camera and close reference separately. |
| Exact head depth and muzzle projection | Low–medium | Parameterized round head and short broad muzzle | Compare side/three-quarter clay; seek clearer in-game side capture before final topology. |
| Neutral standing height/limb lengths | Low | Use fanart only as construction hypothesis | Do not approve as game-accurate from this clip; require matching in-game stance if needed. |
| Back emblem, side star, rear limb markings | Low | Document for later; not modeled as relief | Obtain unobscured in-game back/side reference before painting final texture. |
| Tail position, shape and attachment | Low–medium | Provisional short rounded tail based on fanart/partial silhouette | Check in-game rear and side views. |
| Exact paw-pad arrangement and depth | Medium color / low relief | Shape from supplied close image; keep as future texture detail | Inspect closer sole reference before sculpting pads. |
| Mouth interior and attack expression | Low | Broad muzzle and future mouth space only | Fire-obscured clip cannot establish teeth/tongue/interior. |
| Exact material colors and light response | Low | Clay only at this stage | Later compare controlled lit renders with game captures; avoid sampling screen colors as final albedo. |
| Original animation timing | Low | Store recording timestamps and broad pose order | Measure from a suitable original-rate capture in animation stage. |
| Target hardware and runtime density | Unspecified | Enforce user ceiling; preserve adjustable subdivision | Choose runtime LODs after camera and performance targets are known. |

## Stage 02 review criteria

1. Clay renders from front, side, back and three-quarter views have smooth rounded silhouettes with no unintended pinching.
2. Seated clay pose reads at thumbnail/gameplay scale: large head, compact belly, feet forward, chili and hands clearly separated.
3. Match pose and camera before assessing differences. Do not compare standing fanart height against a seated screen capture.
4. Verify actual evaluated triangles, including active subdivision modifiers and chili. Report count and remain below 1,500,000.
5. Shape controls can be rerun without silently deleting reviewed work; outputs live in the isolated Guoba-v2 source/artifact package.
6. Markings are documented, not treated as raised anatomy. No final shader or texture approval is implied by a clay blockout.
'''
    (HERE / 'reference_bible.md').write_text(text, encoding='utf-8')
    (OUT / 'reference_bible.md').write_text(text, encoding='utf-8')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in SOURCES:
        p.add_argument('--source-' + key.replace('_', '-'), dest='source_' + key)
    args = p.parse_args()
    for directory in (OUT, ORIGINALS, FRAMES):
        directory.mkdir(parents=True, exist_ok=True)
    paths, records = preserve_sources(args)
    meta, extracted = extract_video(paths['gameplay_clip'])
    identity_board(paths)
    timeline_board(extracted)
    pose_board(extracted)
    write_bible(meta, records)
    observations = [{k: v for k, v in x.items() if k != '_image'} for x in extracted]
    outputs = []
    for file in sorted(OUT.rglob('*')):
        if file.is_file() and file.name != 'manifest.json' and not file.name.startswith('_inspection'):
            outputs.append({'path': file.relative_to(ROOT).as_posix(), 'bytes': file.stat().st_size, 'sha256': sha256(file)})
    manifest = {'schema_version': 1, 'stage': '01_reference_preparation', 'scope': 'Reference package and initial blockout estimates only; no original game mesh/shader/timing claims.', 'sources': records, 'source_priority': ['gameplay_clip: pose/movement', 'seated_color: readable identity/features', 'fanart_turnaround: provisional hidden shape'], 'clip_metadata': meta, 'sample_observations': observations, 'normalized_ratios': RATIOS, 'triangle_ceiling': 1500000, 'outputs': outputs}
    payload = json.dumps(manifest, indent=2, ensure_ascii=False)
    (HERE / 'manifest.json').write_text(payload, encoding='utf-8')
    (OUT / 'manifest.json').write_text(payload, encoding='utf-8')
    print(json.dumps({'source_package': str(HERE), 'artifact_package': str(OUT), 'source_hashes': {r['id']: r['sha256'] for r in records}, 'clip_metadata': meta, 'output_count': len(outputs)}, indent=2))


if __name__ == '__main__':
    main()
