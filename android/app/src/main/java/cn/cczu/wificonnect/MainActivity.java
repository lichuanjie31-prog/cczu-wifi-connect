package cn.cczu.wificonnect;

import android.animation.ObjectAnimator;
import android.animation.ValueAnimator;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.ConnectivityManager;
import android.os.Bundle;
import android.provider.Settings;
import android.text.InputType;
import android.view.MotionEvent;
import android.view.View;
import android.view.animation.LinearInterpolator;
import android.widget.Button;
import android.widget.EditText;
import android.widget.TextView;
import android.widget.Toast;

import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.function.Supplier;

public final class MainActivity extends Activity {
    private static final int HOLD_MS = 1100;

    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final AuroraDrawable aurora = new AuroraDrawable();
    private SharedPreferences prefs;
    private TextView title, detail, ipLabel, ipValue, netValue;
    private EditText userInput, passwordInput;
    private Button connectButton, logoutButton, settingsButton, showButton;
    private View hero, settingsPanel;
    private StatusOrb orb;
    private StepTrack steps;
    private GlassDrawable logoutGlass;
    private ValueAnimator hold;
    private boolean busy, retryOnResume = true;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().setBackgroundDrawable(aurora);
        setContentView(R.layout.activity_main);
        prefs = getSharedPreferences("settings", MODE_PRIVATE);
        title = findViewById(R.id.status_title);
        detail = findViewById(R.id.status_detail);
        ipLabel = findViewById(R.id.ip_label);
        ipValue = findViewById(R.id.info_ip);
        netValue = findViewById(R.id.info_net);
        userInput = findViewById(R.id.username);
        passwordInput = findViewById(R.id.password);
        connectButton = findViewById(R.id.connect);
        logoutButton = findViewById(R.id.logout);
        settingsButton = findViewById(R.id.settings_toggle);
        showButton = findViewById(R.id.show_password);
        hero = findViewById(R.id.hero);
        settingsPanel = findViewById(R.id.settings_panel);
        orb = findViewById(R.id.orb);
        steps = findViewById(R.id.steps);

        glass(R.id.logo, 10, true);
        glass(R.id.school, 10, false);
        glass(R.id.hero, 22, false);
        glass(R.id.info_card, 20, false);
        glass(R.id.settings_panel, 20, false);
        glass(R.id.connect, 99, true);
        glass(R.id.save, 99, true);
        glass(R.id.wifi_settings, 99, false);
        glass(R.id.settings_toggle, 99, false);
        glass(R.id.show_password, 99, false);
        logoutGlass = glass(R.id.logout, 99, false);

        ((TextView) findViewById(R.id.info_portal)).setText(prefs.getString("portalHost", Portal.HOST));
        userInput.setText(prefs.getString("username", ""));
        passwordInput.setText(prefs.getString("password", ""));
        if (!hasCredentials()) setSettingsVisible(true);

        connectButton.setOnClickListener(v -> connect());
        findViewById(R.id.save).setOnClickListener(v -> {
            if (connect()) setSettingsVisible(false);
        });
        settingsButton.setOnClickListener(v -> setSettingsVisible(settingsPanel.getVisibility() != View.VISIBLE));
        showButton.setOnClickListener(v -> togglePassword());
        findViewById(R.id.ip_tile).setOnClickListener(v -> copyIp());
        findViewById(R.id.wifi_settings).setOnClickListener(v -> {
            retryOnResume = true;
            startActivity(new Intent(Settings.ACTION_WIFI_SETTINGS));
        });
        glass(R.id.campus_toggle, 99, false);
        glass(R.id.carrier_toggle, 99, false);
        findViewById(R.id.campus_toggle).setOnClickListener(v -> {
            String now = prefs.getString("campus", "cczu");
            prefs.edit().putString("campus", "cczu".equals(now) ? "jlg" : "jlg".equals(now) ? "xzit" : "cczu").apply();
            refreshCampus();
        });
        findViewById(R.id.carrier_toggle).setOnClickListener(v -> {
            prefs.edit().putString("carrier", Portal.XZIT_CARRIER_SUFFIXES[(carrierIndex() + 1) % Portal.XZIT_CARRIER_SUFFIXES.length]).apply();
            refreshCampus();
        });
        refreshCampus();
        wireHoldToLogout();
    }

    private boolean isXzit() {
        return "xzit".equals(prefs.getString("campus", "cczu"));
    }

    private int carrierIndex() {
        String c = prefs.getString("carrier", Portal.XZIT_CARRIER_SUFFIXES[0]);
        for (int i = 0; i < Portal.XZIT_CARRIER_SUFFIXES.length; i++) if (Portal.XZIT_CARRIER_SUFFIXES[i].equals(c)) return i;
        return 0;
    }

    /** 按所选学校更新界面文字、网关地址和运营商按钮。 */
    private void refreshCampus() {
        boolean xzit = isXzit();
        boolean jlg = "jlg".equals(prefs.getString("campus", "cczu"));
        String ssid = xzit ? Portal.XZIT_SSID : jlg ? Portal.JLG_SSID : Portal.SSID;
        String school = xzit ? "徐工程" : jlg ? "江理工" : "常州大学";
        ((Button) findViewById(R.id.campus_toggle)).setText("学校：" + school);
        Button carrier = findViewById(R.id.carrier_toggle);
        carrier.setVisibility(xzit ? View.VISIBLE : View.GONE);
        carrier.setText("运营商：" + Portal.XZIT_CARRIER_NAMES[carrierIndex()]);
        ((TextView) findViewById(R.id.info_portal)).setText(xzit ? Portal.XZIT_HOST : prefs.getString("portalHost", Portal.HOST));
        ((TextView) findViewById(R.id.wifi_target)).setText(ssid);
        ((TextView) findViewById(R.id.school)).setText(school);
        title.setText("先连上 " + ssid);
        ((TextView) findViewById(R.id.header_title)).setText(ssid + " 一键校园网");
        userInput.setHint(xzit ? "学号" : "手机号");
        passwordInput.setHint(xzit ? "校园网密码" : "认证网页发到手机的验证码");
    }

    /** 打开应用、或从 Wi-Fi 设置返回时自动联网。 */
    @Override
    protected void onResume() {
        super.onResume();
        if (retryOnResume && hasCredentials()) connect();
    }

    @Override
    protected void onDestroy() {
        worker.shutdown();
        super.onDestroy();
    }

    private GlassDrawable glass(int id, float radiusDp, boolean accent) {
        View view = findViewById(id);
        GlassDrawable drawable = new GlassDrawable(getResources().getDisplayMetrics().density, radiusDp, accent);
        // 设置背景会重置内边距，这里保留布局里写的值
        int left = view.getPaddingLeft(), top = view.getPaddingTop();
        int right = view.getPaddingRight(), bottom = view.getPaddingBottom();
        view.setBackground(drawable);
        view.setPadding(left, top, right, bottom);
        return drawable;
    }

    private boolean hasCredentials() {
        return !userInput.getText().toString().trim().isEmpty() && passwordInput.length() > 0;
    }

    private boolean connect() {
        String user = userInput.getText().toString().trim();
        String password = passwordInput.getText().toString().trim();
        if (user.isEmpty() || password.isEmpty()) {
            title.setText("请先填写账号和验证码");
            detail.setText("账号是手机号，验证码用认证网页发给你的那条短信");
            setSettingsVisible(true);
            return false;
        }
        prefs.edit().putString("username", user).putString("password", password).apply();
        run("正在连接…", "正在通过 Wi-Fi 向认证网关登录", () -> campus().login(user, password));
        return true;
    }

    private Campus campus() {
        return new Campus(getSystemService(ConnectivityManager.class), prefs);
    }

    private void run(String progress, String hint, Supplier<Campus.Result> task) {
        if (busy) return;
        setBusy(true);
        title.setText(progress);
        detail.setText(hint);
        showPhase(StatusOrb.State.BUSY, R.color.busy);
        steps.set(3, false, false);
        netValue.setText("检测中…");
        worker.execute(() -> {
            Campus.Result r;
            try {
                r = task.get();
            } catch (RuntimeException e) {
                r = new Campus.Result(Portal.Outcome.FAILURE, "连接过程出错", String.valueOf(e.getMessage()), "");
            }
            Campus.Result result = r;
            runOnUiThread(() -> show(result));
        });
    }

    private void show(Campus.Result r) {
        setBusy(false);
        if (r.online()) retryOnResume = false;
        title.setText(r.title);
        detail.setText(r.detail);
        ipValue.setText(r.ip.isEmpty() ? "--" : r.ip);
        if (r.online()) {
            showPhase(StatusOrb.State.OK, R.color.ok);
            steps.set(3, false, true);
            netValue.setText("已联网");
        } else if (r.loggedOut) {
            showPhase(StatusOrb.State.IDLE, R.color.idle);
            steps.set(0, false, false);
            netValue.setText("已下线");
        } else {
            showPhase(StatusOrb.State.FAILED, R.color.bad);
            // 没拿到 IP 说明卡在第一步
            steps.set(r.ip.isEmpty() ? 1 : 3, true, false);
            netValue.setText(r.ip.isEmpty() ? "未连接" : "未认证");
            shake();
            if (r.outcome == Portal.Outcome.CREDENTIAL_ERROR) setSettingsVisible(true);
        }
    }

    private void showPhase(StatusOrb.State state, int colorId) {
        int color = getColor(colorId);
        orb.setState(state);
        aurora.setTone(color);
        netValue.setTextColor(color);
    }

    private void shake() {
        float dp = getResources().getDisplayMetrics().density;
        ObjectAnimator a = ObjectAnimator.ofFloat(hero, View.TRANSLATION_X,
                0, -7 * dp, 6 * dp, -4 * dp, 3 * dp, -dp, 0);
        a.setDuration(420);
        a.start();
    }

    private void setBusy(boolean value) {
        busy = value;
        connectButton.setText(value ? "正在连接…" : "重新连接");
        for (View v : new View[]{connectButton, logoutButton, findViewById(R.id.save)}) {
            v.setEnabled(!value);
            v.setAlpha(value ? 0.4f : 1f);
        }
    }

    private void setSettingsVisible(boolean visible) {
        boolean opening = visible && settingsPanel.getVisibility() != View.VISIBLE;
        settingsPanel.setVisibility(visible ? View.VISIBLE : View.GONE);
        settingsButton.setText(visible ? "收起 ▴" : "设置 ▾");
        if (opening) {
            settingsPanel.setAlpha(0f);
            settingsPanel.setTranslationY(-9 * getResources().getDisplayMetrics().density);
            settingsPanel.animate().alpha(1f).translationY(0f).setDuration(280).start();
        }
    }

    private void togglePassword() {
        boolean hidden = (passwordInput.getInputType() & InputType.TYPE_TEXT_VARIATION_PASSWORD) != 0
                && (passwordInput.getInputType() & InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD)
                != InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD;
        passwordInput.setInputType(InputType.TYPE_CLASS_TEXT | (hidden
                ? InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD : InputType.TYPE_TEXT_VARIATION_PASSWORD));
        passwordInput.setSelection(passwordInput.length());
        showButton.setText(hidden ? "隐藏" : "显示");
    }

    private void copyIp() {
        String ip = ipValue.getText().toString();
        if (ip.equals("--")) return;
        getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("IP", ip));
        ipLabel.setText("✓ 已复制");
        ipLabel.setTextColor(getColor(R.color.ok));
        ipLabel.postDelayed(() -> {
            ipLabel.setText("本机 IP");
            ipLabel.setTextColor(0xFF8B99B0);
        }, 1400);
    }

    private void logout() {
        retryOnResume = false;
        String user = userInput.getText().toString().trim();
        run("正在注销…", "正在向校园网发送注销请求", () -> campus().logout(user));
    }

    /** 按住约 1 秒才下线，防误触。读屏和键盘操作没法按住，改用确认框。 */
    @SuppressLint("ClickableViewAccessibility")
    private void wireHoldToLogout() {
        logoutButton.setTextColor(0xFFFFD5DC);
        logoutButton.setOnClickListener(v -> new AlertDialog.Builder(this)
                .setMessage("注销校园网？")
                .setPositiveButton("注销", (d, which) -> logout())
                .setNegativeButton("取消", null)
                .show());
        logoutButton.setOnTouchListener((v, event) -> {
            if (!v.isEnabled()) return true;
            int action = event.getActionMasked();
            boolean outside = event.getX() < 0 || event.getY() < 0 || event.getX() > v.getWidth() || event.getY() > v.getHeight();
            if (action == MotionEvent.ACTION_DOWN) {
                v.setPressed(true);
                startHold();
            } else if (action == MotionEvent.ACTION_UP && hold != null) {
                if (hold.getAnimatedFraction() < 0.25f) Toast.makeText(this, "按住约 1 秒即可下线", Toast.LENGTH_SHORT).show();
                endHold();
            } else if (action == MotionEvent.ACTION_CANCEL || (action == MotionEvent.ACTION_MOVE && outside)) {
                endHold();
            }
            return true;
        });
    }

    private void startHold() {
        hold = ValueAnimator.ofFloat(0f, 1f);
        hold.setDuration(HOLD_MS);
        hold.setInterpolator(new LinearInterpolator());
        ValueAnimator current = hold;
        hold.addUpdateListener(a -> {
            if (hold != current) return;
            float value = (float) a.getAnimatedValue();
            logoutGlass.setHold(value);
            if (value >= 1f) {
                endHold();
                logout();
            }
        });
        // 系统关闭动画时 ValueAnimator 会瞬间结束，按住时长改用定时器保证
        if (!ValueAnimator.areAnimatorsEnabled()) {
            logoutButton.postDelayed(() -> {
                if (hold != current) return;
                endHold();
                logout();
            }, HOLD_MS);
            return;
        }
        hold.start();
    }

    private void endHold() {
        logoutButton.setPressed(false);
        ValueAnimator current = hold;
        hold = null;
        if (current != null) current.cancel();
        logoutGlass.setHold(0f);
    }
}
