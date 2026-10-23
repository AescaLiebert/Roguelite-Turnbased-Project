"""Durable hand-authored landmark data, sourced from the supplied front and close images.

No image tracing algorithm or noise replacement. Coordinates below were placed against
the 572x248 frontal image. This file is the editable control-point authoring source;
reference_landmarks.json normalizes every path for use by Blender and the SVG proof.
"""
import json, re
from pathlib import Path

HERE = Path(__file__).resolve().parent
W,H=572,248
paths=[]
def add(name,role,path,mirror=False,width=0,zone='side',closed=True):
    if name.startswith('Crest'): zone='center'
    if name.startswith('Canopy'): zone='span'
    if name.startswith('RailLeaf'): zone='span'
    tokens=re.findall(r'[MLCQZ]|-?\d*\.?\d+',path)
    normalized=[]; coord=0
    for t in tokens:
        if t.isalpha(): normalized.append(t);coord=0
        else:
            normalized.append(round(float(t)/(W if coord%2==0 else H),8));coord+=1
    paths.append(dict(name=name,role=role,commands=normalized,mirror=mirror,
                      stroke_width_normalized=width/W,zone=zone,closed=closed))

# Canopy contour uses two separate rails; open space between is genuine geometry.
add('CanopyUpper','structure','M 74 37 L 92 42 L 109 43 L 109 49 L 130 49 L 130 46 L 146 46 L 158 40 L 210 40 L 234 50 L 251 50 L 251 55 L 231 55 L 208 46 L 160 46 L 148 52 L 128 52 L 128 55 L 106 55 L 106 48 L 90 47 L 74 43 Z',True)
add('CanopyLower','structure','M 91 58 L 248 58 C 258 58 260 66 286 67 L 286 72 C 263 72 254 66 247 64 L 91 64 Z',True)
add('CornerRecess','recess','M 5 28 L 70 28 L 66 34 L 49 34 L 49 40 C 62 40 62 48 81 49 L 92 49 L 92 63 L 83 63 L 83 83 L 75 83 L 75 94 L 46 94 L 46 83 L 38 83 L 38 67 L 43 67 L 43 58 C 31 57 24 52 19 46 L 6 46 Z',True)
add('EndcapEave','structure','M 1 23 L 72 23 L 79 28 L 71 32 L 8 32 Z',True)
add('EndcapMeander','trim','M 8 33 L 30 33 L 30 44 L 21 44 L 21 38 L 16 38 L 16 47 L 36 47 L 36 35 L 49 35 L 49 40',True,2.4,closed=False)
add('CornerInlay','trim','M 45 58 L 45 68 L 38 68 L 38 75 L 48 75 L 48 82 L 40 82 L 40 89 L 54 89 L 54 96 L 74 96 L 74 88 L 84 88 L 84 78 L 76 78 L 76 71 L 86 71 L 86 60',True,2.2,closed=False)
add('CornerReturn','trim','M 92 52 C 91 69 80 81 61 82 L 51 82',True,2.6,closed=False)
add('CornerPlinth','structure','M 42 95 L 80 95 L 80 100 L 45 100 Z',True)
# Distinctive paired leaf curls, not generic spiral primitives. Open lobes remain open.
add('CornerScrollUpper','relief','M 49 61 C 41 60 34 53 34 45 C 34 37 42 32 49 35 C 56 37 55 45 50 47 C 46 48 43 45 44 42 C 45 39 49 40 49 43 C 53 41 50 37 47 38 C 41 39 40 47 44 52 C 46 55 49 55 52 54 C 51 57 50 59 49 61 Z',True)
add('CornerScrollLower','relief','M 50 58 C 58 59 64 55 68 51 C 71 47 68 42 65 43 C 62 44 64 49 61 50 C 56 52 52 47 55 43 C 58 38 67 39 71 44 C 77 53 65 61 54 63 Z',True)
add('CornerScrollTail','trim','M 50 55 C 56 64 60 66 68 65 C 60 68 52 66 47 61',True,1.4,closed=False)
# Pierced long-canopy leaf strokes leave the black/sky openings unfilled.
add('RailLeafA','relief','M 165 57 C 163 52 169 49 172 52 C 176 55 169 58 169 56 C 169 54 171 55 172 54 C 169 51 166 55 168 58 Z',True)
add('RailLeafB','relief','M 178 49 C 180 53 186 54 189 55 C 183 55 178 54 174 50 Z',True)
add('RailLeafC','relief','M 194 48 C 191 51 193 55 198 55 C 201 55 202 52 200 50 C 205 53 202 58 196 58 C 190 58 186 54 189 49 Z',True)
# Paired sweeping crest. One outer leaf and separate inner curled leaf form the opening.
add('CrestOuter','structure','M 248 54 C 240 50 237 42 231 37 C 228 34 223 32 218 30 C 229 30 238 33 243 39 C 244 32 250 25 257 23 C 266 20 269 25 274 20 C 279 14 275 14 272 14 C 278 11 280 17 276 22 C 272 27 265 24 259 28 C 251 33 251 38 249 43 C 255 38 259 37 264 39 C 269 41 269 47 265 50 C 268 43 261 42 256 45 C 253 48 254 52 261 53 L 258 57 Z',True)
add('CrestInner','structure','M 261 56 C 269 54 276 51 275 46 C 274 42 270 40 269 36 C 268 32 270 29 267 26 C 274 26 281 32 278 36 C 278 32 275 31 273 31 C 272 38 280 41 282 47 C 286 56 275 59 263 60 Z',True)
add('CrestBase','structure','M 252 55 C 263 55 266 61 273 61 C 277 61 279 57 282 56 L 286 53 L 286 66 C 282 64 281 69 277 68 C 271 63 264 65 257 62 Z',True)
add('CrestBaseCurl','trim','M 273 65 C 273 60 281 60 281 65 C 281 68 277 68 277 65',True,1.4,closed=False)
add('SmallPendant','structure','M 180 65 L 193 65 L 187 80 Z',True)
add('SmallPendantInlay','trim','M 183 68 L 187 75 L 190 68',True,1.1,closed=False)
add('HangingDiamond','facet','M 39 118 L 63 102 L 88 118 L 65 132 Z',True)
add('HangingDiamondNeck','structure','M 50 100 L 76 100 L 72 104 L 54 104 Z',True)
add('HangingDiamondTip','facet','M 53 132 L 76 132 L 74 138 L 66 142 L 57 138 Z',True)
add('LowerOrnament','structure','M 33 174 L 48 174 L 55 169 L 67 169 L 73 174 L 89 174 L 90 180 L 79 180 L 66 216 L 53 190 L 43 182 L 34 182 Z',True)
add('LowerInset','recess','M 47 183 L 56 183 L 65 203 L 76 181 L 82 181 L 66 212 Z',True)
add('LowerLip','trim','M 34 174 L 48 174 L 55 170 L 67 170 L 74 174 L 88 174',True,2.4,closed=False)
# Whole veil is one continuous, two-sided opening; three divisions make four fields.
add('Veil','veil','M 92 64 L 480 64 L 480 164 C 480 184 469 199 449 207 C 441 210 435 211 424 211 L 148 211 C 119 211 92 193 92 166 Z',False,zone='veil')
add('VeilBorder','graphic','M 94 65 L 94 163 C 94 186 117 209 148 209 L 424 209 C 456 209 478 187 478 164 L 478 65',False,1.1,'veil',False)
for i,x in enumerate((187,286,385)):
    add('VeilDivider'+str(i),'divider',f'M {x} 64 L {x} 210',False,2,'veil',False)
add('CloudBorder','graphic','M 112 191 C 108 181 117 178 121 183 C 127 190 117 195 115 190 C 113 185 120 185 120 188 C 123 184 117 182 115 186 C 114 190 121 195 128 194 C 136 193 135 186 131 185 C 127 184 125 189 129 189 C 132 186 135 192 130 195 C 126 197 121 196 118 196 C 131 204 143 198 143 193 C 143 189 139 188 138 191 C 135 187 141 183 146 187 C 154 195 144 201 137 202 L 254 202 C 260 202 266 199 264 195 C 260 192 258 197 261 198 C 255 199 254 194 258 191 C 264 186 273 192 271 198',True,1.1,'cloud',False)
# Central flowing emblem: independently traced curves from the close reference,
# mapped to the front reference's x246..326/y97..186 envelope. No Geo diamond.
add('EmblemOuter','graphic','M 278 97 C 256 99 245 117 247 138 C 249 154 257 162 261 168 C 264 173 263 179 269 181 C 276 183 279 177 275 174 C 271 171 268 177 272 178 C 267 179 265 174 268 171 C 273 167 282 172 281 179 C 279 186 270 187 264 183 C 260 180 261 174 256 169 C 245 160 241 147 242 132 C 243 110 257 96 278 94 Z',False,zone='center')
add('EmblemRingRight','graphic','M 288 96 C 312 96 329 115 329 138 C 329 155 318 168 301 173 C 319 164 325 150 323 135 C 322 116 310 104 293 101 Z',False,zone='center')
add('EmblemRingInner','graphic','M 282 105 C 261 109 251 129 257 146 C 260 155 267 163 278 165 C 263 155 260 143 264 132 C 267 123 274 118 282 119 C 277 123 275 128 275 133 C 277 125 283 124 290 122 C 303 116 298 104 292 99 C 303 107 313 119 307 131 C 304 137 310 142 314 137 C 316 135 316 130 315 127 C 325 139 315 151 306 147 C 300 144 302 137 300 133 C 299 141 295 149 286 153 C 280 157 277 161 286 162 C 296 163 300 159 303 154 C 302 167 284 173 272 163 C 266 156 271 146 280 141 C 289 135 291 129 289 122 C 289 135 278 137 276 144 C 267 134 267 119 282 115 Z',False,zone='center')
add('EmblemLowerTail','graphic','M 280 174 C 290 181 305 174 310 166 C 314 160 320 159 323 163 C 328 169 322 175 318 172 C 314 169 319 166 320 169 C 322 166 319 163 316 166 C 312 173 316 178 310 182 C 302 188 287 184 280 178 Z',False,zone='center')

data=dict(schema_version=1,reference=dict(file='reference-front-dark.png',width=W,height=H,
    source='User supplied front picture; close picture clarifies flowing emblem and relief.',
    trace_kind='Manually curated control points; artistic approximation, not extracted game geometry.'),
    landmarks=dict(outer_envelope=[1/W,14/H,571/W,217/H],usable_veil_envelope=[92/W,64/H,480/W,211/H],
      reference_center=[286/W,0],panel_divisions=[187/W,286/W,385/W]),
    uncertainties=['Hidden rear carving and depth are inferred symmetric blockout.',
      'Front image darkness hides fine corner details; current curves represent major forms only.',
      'Emblem trace is interpretive against low-resolution footage and close picture; refine during graphic stage.',
      'Perspective in lit image gives different corner proportions; frontal silhouette has priority.'],paths=paths)
(HERE/'reference_landmarks.json').write_text(json.dumps(data,indent=2)+'\n')
print('Wrote',len(paths),'editable normalized path groups')

