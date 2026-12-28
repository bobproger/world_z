package ru.realitywalk.quarter;

import android.app.AlertDialog;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.WindowManager;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebView;
import androidx.activity.OnBackPressedCallback;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;
import com.getcapacitor.BridgeActivity;
import com.getcapacitor.WebViewListener;

/** Полноэкранная альбомная активность: системные панели возвращаются жестом и прячутся снова. */
public class MainActivity extends BridgeActivity {

    // Статические поля переживают пересоздание активности.
    private static int rendererDeaths = 0;
    private static long lastDeath = 0;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        hideSystemBars();
        getOnBackPressedDispatcher().addCallback(this, new OnBackPressedCallback(true) {
            @Override
            public void handleOnBackPressed() {
                // Меню закрывает сама игра; прогулку не завершаем, а сворачиваем, чтобы вернуться на то же место.
                getBridge().getWebView().evaluateJavascript("!!(window.__app && window.__app.back())", (closed) -> {
                    if (!"true".equals(closed)) moveTaskToBack(true);
                });
            }
        });
        getBridge().addWebViewListener(new WebViewListener() {
            @Override
            public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
                return recoverRenderer();
            }
        });
    }

    /**
     * Система может снять процесс WebView, когда не хватает памяти. Без обработки закрылось бы всё приложение.
     * Запускаем прогулку заново: игра увидит оборванный запуск и возьмёт профиль легче.
     */
    private boolean recoverRenderer() {
        long now = SystemClock.elapsedRealtime();
        rendererDeaths = now - lastDeath > 180000 ? 1 : rendererDeaths + 1;
        lastDeath = now;
        if (rendererDeaths <= 2) {
            recreate();
            return true;
        }
        new AlertDialog.Builder(this)
            .setTitle(R.string.renderer_title)
            .setMessage(R.string.renderer_text)
            .setCancelable(false)
            .setPositiveButton(R.string.renderer_retry, (d, w) -> { rendererDeaths = 0; recreate(); })
            .setNegativeButton(R.string.renderer_close, (d, w) -> finishAndRemoveTask())
            .show();
        return true;
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) hideSystemBars();
    }

    private void hideSystemBars() {
        WindowCompat.setDecorFitsSystemWindows(getWindow(), false);
        WindowInsetsControllerCompat c = WindowCompat.getInsetsController(getWindow(), getWindow().getDecorView());
        c.setSystemBarsBehavior(WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
        c.hide(WindowInsetsCompat.Type.systemBars());
    }
}
