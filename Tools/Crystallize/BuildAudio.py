"""Validate the authored shield recordings before running the Unity asset builder."""
from pathlib import Path
import wave

root = Path(__file__).resolve().parents[2] / 'Assets/Project/Art/VFX/Crystallize/Audio'
for cue in ('CrystalEntry', 'CrystalHit', 'CrystalRefresh', 'CrystalExpiry', 'CrystalBreak'):
    path = root / (cue + '.wav')
    with wave.open(str(path), 'rb') as clip:
        if clip.getnframes() == 0 or clip.getsampwidth() != 2:
            raise ValueError(f'Expected a non-empty PCM16 shield cue in {path}')
        print(f'{cue} {clip.getnframes() / clip.getframerate():.3f}s')
