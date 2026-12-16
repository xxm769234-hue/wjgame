"""Match complete protagonist attacks to the existing -20 LUFS battle reference."""
import sys,json,copy,hashlib,subprocess
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from scipy.signal import stft,istft
from scipy.ndimage import gaussian_filter
ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools/pc'),str(ROOT/'Tools/Animation'),str(ROOT/'outputs/audio-separation-deps')]
import imageio_ffmpeg
from balance_battle_audio import read_audio,loudness,true_peak,db,denoise,fade_edges,level,load_asset,render,SR,TARGET
from import_minor_enemies import write_yaml,stable_guid,ensure_asset_directory,asset_reference
DEST=ROOT/'Assets/_Project/Resources/BattleAnimations/Audio/Protagonists20261209';ensure_asset_directory(DEST)
OUT=ROOT/'outputs/audio-separation';audit=json.loads((OUT/'separation-report.json').read_text(encoding='utf8'))
reference=json.loads((ROOT/'Builds/PC/20261209-PC-SummonRewardPolish/audio-polish.json').read_text(encoding='utf8'))
assert reference['summary']['targetAttackLufs']==TARGET
rows=[];assets=[];montage=[]
for character,actor,stem in [('moyuan','NormalAttack','普攻'),('moyuan','PowerStrike','普攻'),('moyuan','HeavyStrike','技能2'),('xiazhi','NormalAttack','普攻'),('xiazhi','PowerStrike','技能3'),('xiazhi','HeavyStrike','技能4')]:
 folder=ROOT/f'outputs/{character}-import-20261209';seqpath=ROOT/f'Assets/_Project/Resources/BattleAnimations/Characters/{character.title()}/{character.title()}_{actor}.asset'
 seq=load_asset(seqpath);duration=seq['playbackDuration'];parts=[];used=[];excluded=[]
 for suffix in ('动作层','特效层'):
  name=stem+suffix
  row=next(r for r in audit['rows'] if r['character']==character and r['source']==name+'.wav')
  _,samples=read_audio(folder/'separated-audio'/(name+'-effects.wav'))
  if row['effectsLufs']-row['sourceLufs'] < -32:
   excluded.append(dict(source=name,reason='Track is overwhelmingly music; do not amplify model residue'));continue
  # Additional linked spectral rejection against the explicitly separated music stem.
  if row['musicLufs'] is not None and np.isfinite(row['musicLufs']) and row['musicLufs']>row['effectsLufs']:
   _,music=read_audio(folder/'separated-audio'/(name+'-music.wav'))
   fs=np.stack([stft(c,fs=SR,nperseg=2048,noverlap=1536)[2] for c in samples.T]);ms=np.stack([stft(c,fs=SR,nperseg=2048,noverlap=1536)[2] for c in music.T])
   ratio=np.mean(np.abs(fs)**2,axis=0)/(np.mean(np.abs(ms)**2,axis=0)+1e-16)
   mask=gaussian_filter(np.clip(np.sqrt(ratio/.02),.08,1),sigma=(.8,1.2))
   samples=np.stack([istft(c*mask,fs=SR,nperseg=2048,noverlap=1536)[1][:len(samples)] for c in fs],axis=1)
  parts.append(samples);used.append(name)
 assert parts,(character,actor)
 samples=np.zeros((max(len(x) for x in parts),2))
 for part in parts:samples[:len(part)]+=part
 samples=denoise(samples,SR)
 raw=OUT/f'{character}-{actor}-separated.wav';wavfile.write(raw,SR,samples.astype(np.float32))
 stretched=OUT/f'{character}-{actor}-timed.wav'
 tempo=(len(samples)/SR)/duration
 subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),'-hide_banner','-loglevel','error','-y','-i',str(raw),'-af',f'atempo={tempo:.9f}', '-ar',str(SR),'-c:a','pcm_f32le',str(stretched)],check=True)
 _,samples=read_audio(stretched);length=round(duration*SR);samples=np.pad(samples,((0,max(0,length-len(samples))),(0,0)))[:length]
 samples=level(fade_edges(samples,SR),SR,-17.0);samples[0]=samples[-1]=0
 path=DEST/f'{character.title()}_{actor}.wav';wavfile.write(path,SR,np.rint(np.clip(samples,-1,1)*32767).astype(np.int16))
 template=next((ROOT/'Assets/_Project/Resources/BattleAnimations/Audio/Polished20261203').glob('*.wav.meta'))
 import yaml
 meta=yaml.safe_load(template.read_text(encoding='utf8'));meta['guid']=stable_guid(path.relative_to(ROOT).as_posix());meta['AudioImporter']['defaultSettings'].update(loadType=1,compressionFormat=1,quality=.85);write_yaml(Path(str(path)+'.meta'),meta)
 cue=dict(clip=asset_reference(path,8300000),startFrame=0,endFrame=len(seq['frames']),volume=1,preservePitch=1)
 seq.update(audioCues=[cue],audioCuesIncludeImpacts=1,audioMasterGain=1,audioReferenceDuration=0)
 guid=meta['guid'];clips={guid:read_audio(path)}
 modeled,_=render(seq,{},clips);gain=10**((TARGET-loudness(modeled,SR))/20);seq['audioMasterGain']=gain
 final,maxgain=render(seq,{},clips,gain);assert abs(loudness(final,SR)-TARGET)<.15 and maxgain<=1 and db(true_peak(final))<=-2.7
 doc=yaml.safe_load('\n'.join(seqpath.read_text(encoding='utf8').splitlines()[3:]));doc['MonoBehaviour'].update(seq);write_yaml(seqpath,doc,unity=True)
 montage.extend([final,np.zeros((round(SR*.4),2))])
 rows.append(dict(sequence=seqpath.relative_to(ROOT).as_posix(),output=path.relative_to(ROOT).as_posix(),sourceEffects=used,excluded=excluded,afterLufs=loudness(final,SR),truePeakDbtp=db(true_peak(final)),masterGain=gain,samples=length,sha256=hashlib.sha256(path.read_bytes()).hexdigest(),timing='Pitch-preserving atempo before import; shared runtime fade and battle speed clock'))
 assets.extend([p.relative_to(ROOT).as_posix() for p in (path,Path(str(path)+'.meta'),seqpath)])
 print(character,actor,round(loudness(final,SR),2),round(db(true_peak(final)),2),flush=True)
wavfile.write(OUT/'protagonist-attacks-audition.wav',SR,np.rint(np.clip(np.concatenate(montage),-1,1)*32767).astype(np.int16))
assets.append(DEST.relative_to(ROOT).as_posix()+'.meta')
report=dict(passed=True,model=audit['model'],localOnly=True,referenceAttackCount=reference['summary']['attackCount'],targetLufs=TARGET,attackCount=len(rows),maximumDeviationLu=max(abs(r['afterLufs']-TARGET) for r in rows),attacks=rows,assets=assets,musicStemsImported=False,idleAudioImported=False)
(OUT/'protagonist-audio-check.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf8')
