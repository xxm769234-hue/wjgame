"""Create a clean, mellow water-drop UI cue, replacing the previous ink texture."""
import hashlib,json,sys
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter,sosfiltfilt,resample_poly
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools/pc'))
from balance_battle_audio import read_audio,loudness,true_peak,db
from prepare_panel_button_audio import spectrum
RATE=48000
DURATION=.22

def main():
    target=ROOT/'Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav'
    before_rate,before=read_audio(target)
    original=ROOT/'Assets/_Project/Resources/Audio/UI/ButtonClick.wav'
    nav_rate,nav=read_audio(original)
    t=np.arange(round(RATE*DURATION))/RATE
    # A rounded bubble resonance, with no papery strike, hiss or metallic partials.
    frequency=590+420*(1-np.exp(-t/.026))
    phase=2*np.pi*np.cumsum(frequency)/RATE
    attack=np.sin(np.minimum(t/.008,1)*np.pi/2)**2
    tail=np.exp(-t/.080)
    body=np.sin(phase)*attack*tail
    lower=np.sin(2*np.pi*(370*t+105*(t-.03*(1-np.exp(-t/.03)))))
    body+=lower*attack*np.exp(-t/.060)*.18
    body+=np.sin(phase*1.52+.3)*attack*np.exp(-t/.023)*.045
    delayed=np.zeros_like(body);delay=round(.017*RATE)
    delayed[delay:]=body[:-delay]*.10
    body=sosfiltfilt(butter(3,1800,fs=RATE,output='sos'),body+delayed)
    body-=body.mean()
    body*=attack
    fade=np.clip((t-.175)/.045,0,1)
    body*=.5+.5*np.cos(np.pi*fade)
    body[0]=body[-1]=0
    samples=body[:,None]
    reference=loudness(nav,nav_rate)
    samples*=10**((reference-5.5-loudness(samples,RATE))/20)
    print("True peak dBTP", db(true_peak(samples)))
    assert db(true_peak(samples)) < -7
    pcm=np.rint(samples[:,0]*32767).astype(np.int16)
    wavfile.write(target,RATE,pcm)
    final=pcm[:,None].astype(float)/32768
    out=ROOT/'outputs/soft-water-drop';out.mkdir(exist_ok=True)
    single=out/'柔和水滴声.wav';wavfile.write(single,RATE,pcm)
    audition=np.zeros(RATE*5)
    for start in (.3,1.4,2.5,2.83,3.16,4.2):
        offset=round(start*RATE);audition[offset:offset+len(pcm)]+=final[:,0]
    wavfile.write(out/'柔和水滴声-连续试听.wav',RATE,np.rint(audition*32767).astype(np.int16))
    output=ROOT/'outputs/panel-button-audio';output.mkdir(exist_ok=True)
    preview=np.zeros(round(5.5*RATE));old=resample_poly(before[:,0],RATE,before_rate);navigation=resample_poly(nav[:,0],RATE,nav_rate)
    for start,sound in ((.25,navigation),(1.5,final[:,0]),(2.75,navigation),(4,final[:,0])):
        off=round(start*RATE);preview[off:off+len(sound)]+=sound
    wavfile.write(output/'navigation-panel-comparison.wav',RATE,np.rint(preview*32767).astype(np.int16))
    preview=np.zeros(RATE*4)
    for start,sound in ((.25,old),(1.25,final[:,0]),(2.25,old),(3.25,final[:,0])):
        off=round(start*RATE);preview[off:off+len(sound)]+=sound
    wavfile.write(output/'panel-before-after.wav',RATE,np.rint(preview*32767).astype(np.int16))
    after=spectrum(final,RATE)
    assert len(pcm)==10560 and pcm[0]==pcm[-1]==0
    assert after['harshBandRatioDb'] < -30
    assert abs(loudness(final,RATE)-(reference-5.5))<.1
    report=dict(passed=True,source='Procedural mellow water-drop synthesis; no old ink samples',soundKind='soft-water-drop',outputSha256=hashlib.sha256(target.read_bytes()).hexdigest(),referenceSha256=hashlib.sha256(original.read_bytes()).hexdigest(),sampleRate=RATE,seconds=DURATION,outputSamples=len(pcm),channels=1,panelLufs=loudness(final,RATE),referenceLufs=reference,differenceLu=loudness(final,RATE)-reference,panelGainDb=-5.5,panelTruePeakDbtp=db(true_peak(final)),clippedSamples=int(np.count_nonzero(np.abs(final)>=.999)),beforeSpectrum=spectrum(before,before_rate),afterSpectrum=after,timeStretch=False,trim=False,description='Rounded bubble resonance with a gentle onset and full natural tail.')
    for p in (out/'audio-report.json',output/'audio-match.json'):p.write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf8')
    print(json.dumps(report,ensure_ascii=False,indent=2))
if __name__=='__main__':main()
