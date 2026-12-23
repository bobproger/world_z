package com.kotd.voice;

import android.content.Context;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.AcousticEchoCanceler;
import android.media.audiofx.NoiseSuppressor;
import android.os.Build;
import java.util.ArrayDeque;

/** Android's voice-communication capture path; no software switching off the local speaker.
 * The platform AEC/NS are optional, controlled by the actual phone hardware. */
public final class KotdMic {
    private static final int RATE = 16000, FRAME = 640, LIMIT = 5;
    private final ArrayDeque<short[]> queue = new ArrayDeque<>();
    private volatile AudioRecord record;
    private AcousticEchoCanceler aec;
    private NoiseSuppressor ns;
    private AudioManager manager;
    private int oldMode;
    private boolean modeChanged;
    private boolean speaker;
    private Thread pump;
    private volatile boolean running;
    private volatile boolean echoEnabled;

    public boolean start(Context context) {
        stop();
        try {
            manager = (AudioManager)context.getSystemService(Context.AUDIO_SERVICE);
            if (manager != null) {
                oldMode = manager.getMode();
                try { manager.setMode(AudioManager.MODE_IN_COMMUNICATION); modeChanged = true; }
                catch (RuntimeException ignored) { modeChanged = false; }
            }
            loud();
            int min = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
            if (min <= 0) { stop(); return false; }
            record = new AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION, RATE, AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT, Math.max(min * 2, FRAME * 2 * 4));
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
            record.startRecording();
            if (record.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) { stop(); return false; }
            final AudioRecord active = record;
            running = true;
            pump = new Thread(new Runnable() { public void run() { capture(active); } }, "KOTD voice capture");
            pump.start();
            return true;
        } catch (RuntimeException e) { stop(); return false; }
    }

    /** Без наушников разговор идёт через громкий динамик: иначе телефон считает, что его держат у уха,
     * и вычитает из микрофона не тот звук, поэтому друг слышит себя. */
    private void loud() {
        if (manager == null || !modeChanged) return;
        try {
            for (AudioDeviceInfo d : manager.getDevices(AudioManager.GET_DEVICES_OUTPUTS)) {
                int t = d.getType();
                if (t == AudioDeviceInfo.TYPE_WIRED_HEADSET || t == AudioDeviceInfo.TYPE_WIRED_HEADPHONES || t == AudioDeviceInfo.TYPE_BLUETOOTH_SCO
                    || t == AudioDeviceInfo.TYPE_BLUETOOTH_A2DP || t == AudioDeviceInfo.TYPE_USB_HEADSET || t == 26 /* BLE headset */) return;
            }
            if (Build.VERSION.SDK_INT >= 31) {
                for (AudioDeviceInfo d : manager.getAvailableCommunicationDevices())
                    if (d.getType() == AudioDeviceInfo.TYPE_BUILTIN_SPEAKER) { speaker = manager.setCommunicationDevice(d); return; }
            }
            manager.setSpeakerphoneOn(true);
            speaker = true;
        } catch (RuntimeException ignored) { }
    }

    private void quiet() {
        if (!speaker || manager == null) return;
        speaker = false;
        try { if (Build.VERSION.SDK_INT >= 31) manager.clearCommunicationDevice(); else manager.setSpeakerphoneOn(false); } catch (RuntimeException ignored) { }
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
        if (previous != null) try { previous.release(); } catch (RuntimeException ignored) {}
        synchronized (queue) { queue.clear(); }
        quiet();
        if (manager != null && modeChanged) try {
            if (manager.getMode() == AudioManager.MODE_IN_COMMUNICATION) manager.setMode(oldMode);
        } catch (RuntimeException ignored) {}
        manager = null; modeChanged = false; echoEnabled = false;
    }
}
