package com.arec.survival.auth;

import android.app.Activity;
import android.view.Display;
import android.view.Window;
import android.view.WindowManager;

// Ekran chastotasi (60, 90, 120 Hz): telefon nimani ko'tara olishi va o'yin uchun kerakligini so'rash
public final class ScreenRate {
    private ScreenRate() { }

    public static int max(Activity activity) {
        float best = 60f;
        try {
            Display d = activity.getWindowManager().getDefaultDisplay();
            Display.Mode cur = d.getMode();
            best = cur.getRefreshRate();
            for (Display.Mode m : d.getSupportedModes())
                if (m.getPhysicalWidth() == cur.getPhysicalWidth() && m.getPhysicalHeight() == cur.getPhysicalHeight())
                    best = Math.max(best, m.getRefreshRate());
        } catch (Throwable e) { /* aniqlab bo'lmadi: 60 qoladi */ }
        return Math.round(best);
    }

    public static void set(final Activity activity, final int hz) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    Window w = activity.getWindow();
                    WindowManager.LayoutParams p = w.getAttributes();
                    p.preferredRefreshRate = hz;
                    w.setAttributes(p);
                } catch (Throwable e) { /* telefon ruxsat bermasa, eski chastota qoladi */ }
            }
        });
    }
}
