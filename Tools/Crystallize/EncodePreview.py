"""Label Unity's isolated VFX renders and encode the review clip and contact sheet."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import array
import subprocess
import wave
import imageio_ffmpeg

root = Path(__file__).resolve().parents[2]
frames = root / 'output/CrystallizePreviewFrames'
destination = root / 'Artifacts/CrystallizePlan'
labelled = root / 'output/CrystallizePreviewLabelled'
labelled.mkdir(parents=True, exist_ok=True)
font = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 20)
small = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 14)

def phase(frame):
    if frame < 11: return 'Entry'
    if frame < 29: return 'Active'
    if frame < 33: return 'Hit'
    if frame < 43: return 'Active'
    if frame < 49: return 'Refresh'
    if frame < 65: return 'Active'
    if frame < 74: return 'Natural expiry'
    if frame < 82: return 'Inactive'
    if frame < 94: return 'Entry'
    if frame < 120: return 'Active'
    if frame < 127: return 'Shield break'
    return 'Inactive'

for frame in range(144):
    image = Image.open(frames / f'{frame:03}.png').convert('RGB')
    draw = ImageDraw.Draw(image)
    draw.text((24, 17), 'ROUND GEO SHIELD', font=font, fill='#f2c976')
    draw.text((24, 47), phase(frame), font=font, fill='#f4efe5')
    draw.text((24, 609), 'Unity render / neutral mannequin / spherical XYZ scale', font=small, fill='#a7b4c5')
    image.save(labelled / f'{frame:03}.png')

rate = 22050
mix = [0] * (rate * 6)
audio = root / 'Assets/Project/Art/VFX/Crystallize/Audio'
for frame, name in [(0, 'Entry'), (29, 'Hit'), (43, 'Refresh'), (65, 'Expiry'), (82, 'Entry'), (120, 'Break')]:
    with wave.open(str(audio / f'Crystal{name}.wav'), 'rb') as source:
        samples = array.array('h', source.readframes(source.getnframes()))
    start = int(frame * rate / 24)
    for i, sample in enumerate(samples):
        if start + i < len(mix): mix[start + i] += int(sample * .3)
with wave.open(str(labelled / 'cues.wav'), 'wb') as output:
    output.setparams((1, 2, rate, 0, 'NONE', 'not compressed'))
    output.writeframes(array.array('h', [max(-32768, min(32767, v)) for v in mix]).tobytes())
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), '-y', '-loglevel', 'warning', '-framerate', '24',
    '-i', str(labelled / '%03d.png'), '-i', str(labelled / 'cues.wav'), '-c:v', 'libx264',
    '-crf', '19', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-movflags', '+faststart', '-shortest',
    str(destination / 'shield-lifecycle.mp4')], check=True)

sheet = Image.new('RGB', (1200, 720), '#0b111a')
draw = ImageDraw.Draw(sheet)
for i, name in enumerate(['entry', 'active', 'hit', 'refresh', 'expiry', 'break', 'wide']):
    tile = Image.open(destination / f'shield-{name}.png').convert('RGB')
    tile.thumbnail((290, 292))
    x, y = (i % 4) * 300, (i // 4) * 350
    sheet.paste(tile, (x + (300-tile.width)//2, y + 40))
    draw.text((x + 15, y + 12), name.title(), font=font, fill='#f2c976')
draw.text((916, 390), 'Spherical shield', font=font, fill='#f2c976')
draw.text((916, 426), 'Equal XYZ scale\nFull body coverage\nShared status profile\nPooled lifecycle', font=small, spacing=10, fill='#bcc8d8')
sheet.save(destination / 'shield-contact-sheet.jpg', quality=94)
print(destination / 'shield-lifecycle.mp4')
