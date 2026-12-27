package com.eronya.ui;

import android.app.Activity;
import android.graphics.Rect;
import android.os.Build;
import android.view.View;
import android.view.ViewTreeObserver;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import androidx.annotation.Keep;
import java.util.function.IntConsumer;

/** One observer attached to Unity's activity, without replacing its insets or focus listeners. */
@Keep
public final class EronyaWindow implements ViewTreeObserver.OnGlobalLayoutListener,
        ViewTreeObserver.OnWindowFocusChangeListener, View.OnAttachStateChangeListener {
    private final View decor, content;
    private final IntConsumer notify;
    private final Rect visible = new Rect();
    private final int[] location = new int[2];
    private int last = -2;
    private boolean typing;
    private final Runnable restore = this::restoreImmersive;

    public static void install(Activity activity, IntConsumer observer) {
        activity.runOnUiThread(() -> {
            if (!activity.isFinishing() && !activity.isDestroyed()) new EronyaWindow(activity, observer);
        });
    }

    private EronyaWindow(Activity activity, IntConsumer observer) {
        decor = activity.getWindow().getDecorView();
        content = activity.findViewById(android.R.id.content);
        notify = observer;
        decor.addOnAttachStateChangeListener(this);
        if (decor.isAttachedToWindow()) onViewAttachedToWindow(decor);
    }

    @Override public void onViewAttachedToWindow(View v) {
        ViewTreeObserver tree = decor.getViewTreeObserver();
        tree.addOnGlobalLayoutListener(this);
        tree.addOnWindowFocusChangeListener(this);
        onGlobalLayout();
        scheduleRestore();
    }

    @Override public void onViewDetachedFromWindow(View v) {
        decor.removeCallbacks(restore);
        ViewTreeObserver tree = decor.getViewTreeObserver();
        if (tree.isAlive()) {
            tree.removeOnGlobalLayoutListener(this);
            tree.removeOnWindowFocusChangeListener(this);
        }
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        decor.removeCallbacks(restore);
        if (focused) {
            onGlobalLayout();
            scheduleRestore();
        }
    }

    @Override public void onGlobalLayout() {
        int h = content.getHeight();
        if (h <= 0 || decor.getHeight() <= 0) return;
        boolean wasTyping = typing;
        WindowInsets insets = decor.getRootWindowInsets();
        int bottom;
        if (Build.VERSION.SDK_INT >= 30 && insets != null) {
            int ime = WindowInsets.Type.ime();
            typing = insets.isVisible(ime);
            bottom = decor.getHeight() - insets.getInsets(ime).bottom;
            content.getLocationInWindow(location);
        } else {
            // Before API 30 the visible frame is in screen coordinates. Exclude
            // navigation buttons and compare against the content after adjustResize.
            decor.getWindowVisibleDisplayFrame(visible);
            if (visible.isEmpty()) return;
            decor.getLocationOnScreen(location);
            int nav = insets == null ? 0 : insets.getStableInsetBottom();
            typing = location[1] + decor.getHeight() - visible.bottom >
                    Math.max(nav, 80 * decor.getResources().getDisplayMetrics().density);
            bottom = visible.bottom;
            content.getLocationOnScreen(location);
        }
        int covered = typing ? Math.min(h, Math.max(0, location[1] + h - bottom)) : 0;
        int fraction = Math.round(100000f * covered / h);
        if (last != fraction) {
            last = fraction;
            notify.accept(fraction);
        }
        if (typing) decor.removeCallbacks(restore);
        else if (wasTyping || (Build.VERSION.SDK_INT < 30 && decor.hasWindowFocus()
                && (decor.getSystemUiVisibility() & View.SYSTEM_UI_FLAG_HIDE_NAVIGATION) == 0)) {
            scheduleRestore();
        }
    }

    private void scheduleRestore() {
        if (typing || !decor.hasWindowFocus() || !decor.isAttachedToWindow()) return;
        decor.removeCallbacks(restore);
        decor.postDelayed(restore, 180);
    }

    @SuppressWarnings("deprecation")
    private void restoreImmersive() {
        if (typing || !decor.hasWindowFocus() || !decor.isAttachedToWindow()) return;
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController controller = decor.getWindowInsetsController();
            if (controller != null) {
                controller.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
                controller.hide(WindowInsets.Type.systemBars());
            }
        } else {
            int flags = decor.getSystemUiVisibility();
            int immersive = flags | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                    | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                    | View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION;
            if (flags != immersive) decor.setSystemUiVisibility(immersive);
        }
    }
}
