import sys,time,torch,soundfile as sf
torch.set_num_threads(4)
from qwen_tts import Qwen3TTSModel
m=Qwen3TTSModel.from_pretrained("Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign",device_map="cpu",dtype=torch.float32)
V={
"sci":("You can... talk?","Young man, about 25, soft tenor. Speaks under his breath, frightened and amazed, with a slight tremble in his voice. Native American English speaker."),
"boss":("You may study any object you like. But there is one rule... Never. Open. This cage.","Man of about 55, low, cold, commanding baritone with a slight rasp. Speaks slowly, calmly and menacingly. Native American English speaker."),
"cre":("Hey... Can you hear me? ... Only to those who are not afraid of me. ... Turn off the security cameras. ... Please... ... They're not watching me. ... They're watching you. ... Finally... you opened the door.","Mysterious otherworldly creature. Quiet, insinuating, hoarse half-whisper, low male voice, breathy. Slow, tender and creepy, clear diction, pauses between phrases. Native English speaker."),
"nar":("There was only one thing he was forbidden to do: open this cage. ... A young scientist got a job in a secret laboratory. ... On his very first day, he was shown Chamber Zero Zero Six. ... But the director didn't tell him the whole truth. ... That night, the scientist was left alone. ... He believed it. And turned off the cameras. ... The scientist glanced at the monitor. Chamber Zero Zero Six was empty. ... But when he turned around...","Man of about 35, deep expressive voice of a horror storyteller. Tense, intriguing, brisk pace, crisp diction. Native American English speaker."),
}
for j in sys.argv[1:]:
    k,seed=j.split(':');torch.manual_seed(int(seed));t=time.time()
    w,sr=m.generate_voice_design(text=V[k][0],language="English",instruct=V[k][1])
    sf.write(f"raw_en/{k}_{seed}.wav",w[0],sr);print(k,seed,round(len(w[0])/sr,1),"s audio in",round(time.time()-t),flush=True)
