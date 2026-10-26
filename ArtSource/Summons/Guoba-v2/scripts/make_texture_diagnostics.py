"""UV checker and downsampled review assets, separate from authored paint maps."""
from pathlib import Path
import json
from PIL import Image,ImageDraw,ImageFont

SOURCE=Path(__file__).resolve().parents[1]
ARTIFACTS=SOURCE.parents[2]/'Artifacts/Summons/Guoba-v2/Stage05-06'

def main():
    size=4096;tiles=32;step=size//tiles
    image=Image.new('RGB',(size,size));draw=ImageDraw.Draw(image)
    font=ImageFont.truetype('C:/Windows/Fonts/consolab.ttf',32)
    for y in range(tiles):
        for x in range(tiles):
            x0,y0=x*step,y*step
            draw.rectangle((x0,y0,x0+step,y0+step),fill=('#d8bc79' if (x+y)%2 else '#3f6f86'))
            draw.text((x0+10,y0+38),f'{x:02X}{31-y:02X}',font=font,fill='#ffffff')
            draw.line((x0+step//2,y0+30,x0+step//2,y0+10),fill='white',width=4)
            draw.line((x0+step//2-7,y0+18,x0+step//2,y0+10,x0+step//2+7,y0+18),fill='white',width=3)
    image.save(SOURCE/'Textures/Guoba_UVChecker.png')
    for name in ('BaseColor','ShadowColor','ControlMap'):
        image=Image.open(SOURCE/'Textures'/f'Guoba_{name}.png')
        image.resize((1024,1024),Image.Resampling.LANCZOS).save(ARTIFACTS/f'{name}_1K_review.png')
    layout=json.loads((ARTIFACTS/'uv_layout.json').read_text())
    image=Image.open(SOURCE/'Textures/Guoba_BaseColor.png').convert('RGBA')
    overlay=Image.new('RGBA',image.size);draw=ImageDraw.Draw(overlay)
    for obj in layout:
        for polygon in obj['polygons']:
            points=[(u*size,(1-v)*size) for u,v in polygon]
            draw.line(points+[points[0]],fill=(18,30,44,110),width=2)
    Image.alpha_composite(image,overlay).convert('RGB').save(ARTIFACTS/'05_uv_layout_overlay.png')
    print('DIAGNOSTICS_COMPLETE',flush=True)

if __name__=='__main__':main()
