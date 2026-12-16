"""Local TIGER-DnR source separation; only the effects stem is eligible for Unity."""
import sys,types,json,hashlib,math
from pathlib import Path
import numpy as np
import torch
from scipy.io import wavfile
from scipy.signal import resample_poly
from safetensors.torch import load_file
ROOT=Path(__file__).resolve().parents[2]
repo=ROOT/'outputs/audio-separation/TIGER-main'
for name,folder in [('look2hear',repo/'look2hear'),('look2hear.models',repo/'look2hear/models'),('look2hear.layers',repo/'look2hear/layers')]:
 module=types.ModuleType(name);module.__path__=[str(folder)];sys.modules[name]=module
from look2hear.models.tiger_dnr import TIGERDNR
sys.path.insert(0,str(ROOT/'Tools/pc'))
from balance_battle_audio import read_audio,loudness,db
config=ROOT/'outputs/audio-separation/tiger/config.json';weights=config.with_name('model.safetensors')
torch.set_num_threads(4)
model=TIGERDNR(**json.loads(config.read_text(encoding='utf8')))
model.load_state_dict(load_file(str(weights)),strict=True);model.cuda().eval()
rows=[]
for character in ('moyuan','xiazhi'):
 folder=ROOT/f'outputs/{character}-import-20261209';dest=folder/'separated-audio';dest.mkdir(exist_ok=True)
 for path in sorted((folder/'original-audio').glob('*.wav')):
  rate,x=read_audio(path);gain=10**((-20-loudness(x,rate))/20);audio=resample_poly(x*gain,147,160,axis=0)
  separated=[];music=[]
  for channel in range(audio.shape[1]):
   with torch.inference_mode():
    source=torch.from_numpy(audio[:,channel].astype(np.float32))[None,None].cuda()
    fx=model.wav_chunk_inference(model.effect,source)[1].squeeze().cpu().numpy()
    bg=model.wav_chunk_inference(model.music,source)[0].squeeze().cpu().numpy()
   separated.append(fx);music.append(bg)
  effects=resample_poly(np.stack(separated,axis=1)/gain,160,147,axis=0)[:len(x)]
  bg=resample_poly(np.stack(music,axis=1)/gain,160,147,axis=0)[:len(x)]
  wavfile.write(dest/(path.stem+'-effects.wav'),rate,effects.astype(np.float32))
  wavfile.write(dest/(path.stem+'-music.wav'),rate,bg.astype(np.float32))
  row=dict(character=character,source=path.name,samples=len(x),sourceLufs=loudness(x,rate),effectsLufs=loudness(effects,rate),musicLufs=loudness(bg,rate),sourceSha256=hashlib.sha256(path.read_bytes()).hexdigest())
  row = {key: (None if isinstance(value,float) and not math.isfinite(value) else value) for key,value in row.items()}
  rows.append(row);print(json.dumps(row,ensure_ascii=True),flush=True)
report=dict(model='JusperLee/TIGER-DnR',weightsSha256=hashlib.sha256(weights.read_bytes()).hexdigest(),localOnly=True,uploadedAudio=False,rows=rows)
(ROOT/'outputs/audio-separation/separation-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf8')
