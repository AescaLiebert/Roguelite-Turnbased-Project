"""Original, quiet crystal cues for the shield profile; no third-party samples."""
from pathlib import Path
import math
import random
import struct
import wave

root = Path(__file__).resolve().parents[2] / 'Assets/Project/Art/VFX/Crystallize/Audio'
root.mkdir(parents=True, exist_ok=True)
rate = 22050
random.seed(34071)
for name, length, frequencies in [
    ('CrystalEntry', .48, [880, 1320, 1760, 2640]), ('CrystalHit', .14, [1480, 2220, 3100]),
    ('CrystalRefresh', .26, [1046, 1569, 2093]), ('CrystalExpiry', .4, [660, 990, 1320]),
    ('CrystalBreak', .3, [1100, 1730, 2500, 3900])]:
    samples = []
    for i in range(int(length * rate)):
        t = i/rate
        attack = min(1, t/.008)
        decay = math.exp(-t * (14 if name == 'CrystalHit' else 10))
        value = sum(math.sin(math.tau*f*t + .04*math.sin(t*40)) / (j+2) for j,f in enumerate(frequencies))
        if name == 'CrystalBreak': value += (random.random()*2-1)*.35*math.exp(-t*16)
        value = max(-1, min(1, value*attack*decay*.32))
        samples.append(struct.pack('<h', int(value * 32767)))
    with wave.open(str(root/(name+'.wav')), 'wb') as output:
        output.setnchannels(1); output.setsampwidth(2); output.setframerate(rate); output.writeframes(b''.join(samples))
print('Created five original shield cues in', root)
