"""Package deterministic Unity captures as review media; never edits production maps.

Run after BuildJadeScreenAnimated.CaptureFrame at 30 fps. Requires the existing
host Pillow/imageio_ffmpeg utilities. Clips are silent visual fixtures, not gameplay
recordings or proof of reference fidelity/audio/target-device performance.
"""
from pathlib import Path
import json, math
from PIL import Image
import imageio_ffmpeg

ROOT=Path(__file__).resolve().parents[4]
OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/Animation'
SIZE=(1280,480)
result={}
for state,duration,label in [('Appearing',1.35,'Spawn'),('Breaking',.85,'Break'),
                             ('Despawning',.65,'Despawn'),('Absorbing',.42,'AbsorbHit')]:
    frames=[]
    for i in range(math.ceil(duration*30)+1):
        # C# Mathf.RoundToInt uses banker's rounding; Python round matches it.
        milliseconds=round(min(i/30,duration)*1000)
        path=OUT/f'Frames/{state}/{milliseconds:04d}-neutral/neutral-front.png'
        assert path.exists(),f'Missing Unity capture {path}'
        frames.append(Image.open(path).convert('RGB').resize(SIZE,Image.Resampling.LANCZOS))
    frames.extend([frames[-1]]*18)
    mp4=OUT/f'JadeScreen-{label}.mp4'
    encoder=imageio_ffmpeg.write_frames(str(mp4),SIZE,fps=30,codec='libx264',
        pix_fmt_in='rgb24',output_params=['-crf','18','-movflags','+faststart'])
    encoder.send(None)
    for frame in frames:encoder.send(frame.tobytes())
    encoder.close()
    # A common palette prevents animated GIF palette flicker between captures.
    palette_sheet=Image.new('RGB',(320,120*len(frames)))
    for i,frame in enumerate(frames):palette_sheet.paste(frame.resize((320,120)),(0,120*i))
    palette=palette_sheet.quantize(colors=192)
    gif_frames=[f.quantize(palette=palette,dither=Image.Dither.NONE) for f in frames]
    gif=OUT/f'JadeScreen-{label}.gif'
    gif_frames[0].save(gif,save_all=True,append_images=gif_frames[1:],duration=33,loop=0,optimize=False)
    result[label]=dict(source=state,authored_duration=duration,fps=30,end_hold=.6,
        size=SIZE,mp4=str(mp4.relative_to(ROOT)).replace('\\','/'),gif=str(gif.relative_to(ROOT)).replace('\\','/'))
(OUT/'previews.json').write_text(json.dumps(dict(previews=result,
    scope='Silent deterministic Unity visual fixtures. End holds are review padding, not resolver waits.'),indent=2)+'\n')
print(json.dumps(result))
