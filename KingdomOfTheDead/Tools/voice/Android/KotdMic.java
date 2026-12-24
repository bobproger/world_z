package com.kotd.voice;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.AcousticEchoCanceler;
import android.media.audiofx.AutomaticGainControl;
import android.media.audiofx.NoiseSuppressor;
import android.net.Uri;
import android.provider.Settings;
import java.util.ArrayDeque;

/** Микрофон для разговора в игре. Телефон остаётся в обычном режиме, а не в режиме звонка: в звонке многие телефоны
 * приглушают звук игры, а кнопки громкости меняют громкость звонка, поэтому друга почти не слышно.
 * Подавление эха и шума берётся у самого телефона, если они в нём есть. */
public final class KotdMic {
    private static final int RATE = 16000, FRAME = 640, LIMIT = 15;
    private static final int[] SOURCES = { MediaRecorder.AudioSource.VOICE_COMMUNICATION, MediaRecorder.AudioSource.MIC, MediaRecorder.AudioSource.VOICE_RECOGNITION };
    private final ArrayDeque<short[]> queue = new ArrayDeque<>();
    private volatile AudioRecord record;
    private AcousticEchoCanceler aec;
    private NoiseSuppressor ns;
    private AutomaticGainControl agc;
    private Thread pump;
    private volatile boolean running;
    private volatile boolean echoEnabled;

    /** kind — какой вход микрофона пробовать: если один молчит, игра берёт следующий. */
    public boolean start(final Activity activity, int kind) {
        stop();
        try {
            activity.runOnUiThread(new Runnable() { public void run() { activity.setVolumeControlStream(AudioManager.STREAM_MUSIC); } });
            int min = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
            if (min <= 0) { stop(); return false; }
            record = new AudioRecord(SOURCES[Math.floorMod(kind, SOURCES.length)], RATE, AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT, Math.max(min * 2, FRAME * 2 * 8));
            if (record.getState() != AudioRecord.STATE_INITIALIZED) { stop(); return false; }
            int session = record.getAudioSessionId();
            try {
                if (AcousticEchoCanceler.isAvailable()) {
                    aec = AcousticEchoCanceler.create(session);
                    if (aec != null) { aec.setEnabled(true); echoEnabled = aec.getEnabled(); }
                }
            } catch (RuntimeException ignored) { echoEnabled = false; }
            try { if (NoiseSuppressor.isAvailable()) { ns = NoiseSuppressor.create(session); if (ns != null) ns.setEnabled(true); } }
            catch (RuntimeException ignored) { }
            try { if (AutomaticGainControl.isAvailable()) { agc = AutomaticGainControl.create(session); if (agc != null) agc.setEnabled(true); } }
            catch (RuntimeException ignored) { }
            record.startRecording();
            if (record.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) { stop(); return false; }
            final AudioRecord active = record;
            running = true;
            pump = new Thread(new Runnable() { public void run() { capture(active); } }, "KOTD voice capture");
            pump.start();
            return true;
        } catch (RuntimeException e) { stop(); return false; }
    }

    /** Громкость звука на телефоне, от 0 до 100: при почти нулевой друга не услышать. */
    public static int volume(Context context) {
        try {
            AudioManager m = (AudioManager)context.getSystemService(Context.AUDIO_SERVICE);
            int most = m.getStreamMaxVolume(AudioManager.STREAM_MUSIC);
            return most <= 0 ? 100 : m.getStreamVolume(AudioManager.STREAM_MUSIC) * 100 / most;
        } catch (RuntimeException e) { return 100; }
    }

    /** Страница игры в настройках телефона: оттуда возвращают запрещённый микрофон. */
    public static void permissions(Activity activity) {
        try {
            Intent i = new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", activity.getPackageName(), null));
            activity.startActivity(i);
        } catch (RuntimeException ignored) { }
    }

    private void capture(AudioRecord active) {
        android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_AUDIO);
        try {
            short[] frame = new short[FRAME]; int at = 0;
            while (running && record == active) {
                int n = active.read(frame, at, FRAME - at);
                if (n <= 0) break;
                at += n;
                if (at == FRAME) {
                    synchronized (queue) { while (queue.size() >= LIMIT) queue.removeFirst(); queue.addLast(frame); }
                    frame = new short[FRAME]; at = 0;
                }
            }
        } finally { if (record == active) running = false; }
    }

    public short[] next() { synchronized (queue) { return queue.pollFirst(); } }
    public boolean alive() { return running; }
    public boolean echoCancellationEnabled() { return echoEnabled; }

    public void stop() {
        running = false;
        AudioRecord previous = record; record = null;
        if (previous != null) try { previous.stop(); } catch (RuntimeException ignored) {}
        if (pump != null) {
            try { pump.join(250); } catch (InterruptedException e) { Thread.currentThread().interrupt(); }
            pump = null;
        }
        if (aec != null) { try { aec.release(); } catch (RuntimeException ignored) {} aec = null; }
        if (ns != null) { try { ns.release(); } catch (RuntimeException ignored) {} ns = null; }
        if (agc != null) { try { agc.release(); } catch (RuntimeException ignored) {} agc = null; }
        if (previous != null) try { previous.release(); } catch (RuntimeException ignored) {}
        synchronized (queue) { queue.clear(); }
        echoEnabled = false;
    }
}
