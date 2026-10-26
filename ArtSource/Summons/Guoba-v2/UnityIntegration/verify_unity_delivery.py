"""Verify the actual private Unity delivery before non-script asset staging."""
from pathlib import Path
from collections import Counter
import argparse,hashlib,json,tempfile
from PIL import Image

SOURCE=Path(__file__).resolve().parents[1]
PROJECT=SOURCE.parents[2]
ARTIFACTS=PROJECT/'Artifacts/Summons/Guoba-v2/Stage07-08/Unity'

def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def main():
    p=argparse.ArgumentParser();p.add_argument('--isolated',type=Path,required=True);p.add_argument('--visual-reviewed',action='store_true');a=p.parse_args()
    isolated=a.isolated.resolve()
    if isolated.parent!=Path(tempfile.gettempdir()).resolve() or not isolated.name.startswith('CodexGuobaRigValidation_'):raise ValueError('Unexpected private project')
    report=json.loads((ARTIFACTS/'unity_import_validation.json').read_text())
    exported=json.loads((SOURCE/'Export/export_manifest.json').read_text())
    generated=isolated/'Assets/Project/Art/Summons/GuobaV2'
    expected={'Guoba_Idle':2,'Guoba_Summon':1,'Guoba_Attack':1.5,'Guoba_Despawn':.6}
    checks={'private_import_pass':report['status']=='PASS_REQUIRES_VISUAL_REVIEW',
      'active_gamma':report['colorSpace']==report['activeColorSpace']=='Gamma',
      'generic_avatar_and_socket':report['genericAvatar'] and report['hasFireSocket'],
      'no_runtime_scripts':report['noRuntimeScripts'],
      'controller_playback':report['controllerPlaybackValidated'],
      'animated_culling_bounds':report['cullingBoundsValidated'],
      'export_identity':sha(SOURCE/'Export/GuobaV2.fbx')==report['importedFbxSha256']==sha(generated/'Models/GuobaV2.fbx'),
      'compiled_source_identity':sha(SOURCE/'UnityIntegration/GuobaV2Import.cs')==sha(isolated/'Assets/Editor/GuobaV2Import.cs'),
      'lod_counts':report['lodTriangles']==[row['triangles'] for row in exported['lods']],
      'triangle_budget':report['triangles']+report['firePreviewMaximumTriangles']<=1500000,
      'all_skin_vertices':len(report['meshes'])==21 and all(m['finite'] and m['normalizedWeights'] and m['maximumInfluences']<=4 for m in report['meshes']),
      'clip_durations':set(c['name'] for c in report['clips'])==set(expected) and all(abs(c['duration']-expected[c['name']])<1e-5 for c in report['clips']),
      'loop_flag':all(c['loop']==(c['name']=='Guoba_Idle') for c in report['clips']),
      'textures_match_source':all(sha(SOURCE/'Textures'/f'Guoba_{name}.png')==sha(generated/'Textures'/f'Guoba_{name}.png') for name in ('BaseColor','ShadowColor','ControlMap')),
      'visual_review_recorded':a.visual_reviewed}
    image_path=ARTIFACTS/'Guoba_BaseColor_Diagnostic.png'
    image=Image.open(image_path).convert('RGB');colors=Counter(image.get_flattened_data())
    palette=[(246,188,93),(254,249,231),(83,61,36),(245,72,69)]
    counts={str(e):sum(n for color,n in colors.items() if max(abs(x-y) for x,y in zip(color,e))<=1) for e in palette}
    checks['gpu_gamma_palette_roundtrip']=all(n>100 for n in counts.values())
    renders={path.name:sha(path) for path in ARTIFACTS.glob('Guoba_*.png')}
    checks['all_character_renders_present']=len(renders)==21
    result={'status':'PASS' if all(checks.values()) else 'FAIL','checks':checks,'palette_pixels_within_one_8bit_step':counts,
      'render_sha256':renders,'source_fbx_sha256':report['importedFbxSha256'],'compiled_importer_sha256':sha(SOURCE/'UnityIntegration/GuobaV2Import.cs'),
      'isolated_project':str(isolated),'visual_review_scope':'Facing, closed muzzle, full-frame summon/idle/attack/despawn, palette and fire timing. Unity CPU skin samples rendered through URP; no GPU skin performance certification.'}
    (ARTIFACTS/'unity_delivery_validation.json').write_text(json.dumps(result,indent=2))
    print(json.dumps(result,indent=2))
    if result['status']!='PASS':raise SystemExit(1)

if __name__=='__main__':main()
