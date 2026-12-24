# «НЕ ОТКРЫВАЙ КЛЕТКУ» — серия 1

`seriya-1.mp4` — готовая серия: 1080×1920, 30 к/с, 73 с, со звуком и субтитрами.

## Как изменить и пересобрать (`src/`)

| Файл | Что внутри |
|---|---|
| `timeline.py` | реплики, время начала, текст субтитров (`*слово*` — цветной акцент) |
| `shots.js` | раскадровка: каждый план с временем начала и конца |
| `chars.js` | персонажи: учёный, руководитель, объект №006 |
| `sets.js` | декорации: коридор, камера №006, пультовая |
| `mix.py` | музыка, эффекты, сведение |
| `voice/` | дубли озвучки и `gen.py`, которым они созданы |

```bash
python timeline.py                # data.js + дорожки голосов
python mix.py && bash master.sh   # звук → audio/master.wav
./run.sh final 0 73 30            # картинка → parts/final.mp4
ffmpeg -i parts/final.mp4 -i audio/master.wav -c:v libx264 -crf 23 -maxrate 6500k -bufsize 13000k -c:a aac -b:a 192k -movflags +faststart seriya-1.mp4
```

Нужны Node + Playwright (Chromium), ffmpeg, Python с `numpy scipy librosa soundfile`.
Голоса синтезированы моделью Qwen3-TTS VoiceDesign (Apache-2.0), шрифты — SIL OFL, музыка и эффекты сгенерированы в `mix.py`.
