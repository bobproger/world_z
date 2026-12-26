# «НЕ ОТКРЫВАЙ КЛЕТКУ» — серия 1

- `seriya-1.mp4` — серия 1 на русском
- `episode-1-en.mp4` — та же серия на английском (озвучка, субтитры, надписи в кадре)

Обе: 1080×1920, 30 к/с, 73 с.

## Как изменить и пересобрать (`src/`)

| Файл | Что внутри |
|---|---|
| `timeline.py` | реплики, время начала, текст субтитров (`*слово*` — цветной акцент) |
| `shots.js` | раскадровка: каждый план с временем начала и конца |
| `chars.js` | персонажи: учёный, руководитель, объект №006 |
| `sets.js` | декорации: коридор, камера №006, пультовая |
| `mix.py` | музыка, эффекты, сведение |
| `voice/` | дубли озвучки и `gen.py`, которым они созданы; английские — в `voice/en/` |
| `lines_en.py`, `i18n.js` | английские реплики с субтитрами и перевод надписей в кадре |

```bash
python timeline.py                # data.js + дорожки голосов
python mix.py && bash master.sh   # звук → audio/master.wav
./run.sh final 0 73 30            # картинка → parts/final.mp4
ffmpeg -i parts/final.mp4 -i audio/master.wav -c:v libx264 -crf 23 -maxrate 6500k -bufsize 13000k -c:a aac -b:a 192k -movflags +faststart seriya-1.mp4
```

Английская версия собирается теми же командами с `export VLANG=en`: появятся `data_en.js`, `audio/en/master.wav`; рендер — `./run.sh en 0 73 30`.

Нужны Node + Playwright (Chromium), ffmpeg, Python с `numpy scipy librosa soundfile`.
Голоса синтезированы моделью Qwen3-TTS VoiceDesign (Apache-2.0), шрифты — SIL OFL, музыка и эффекты сгенерированы в `mix.py`.
