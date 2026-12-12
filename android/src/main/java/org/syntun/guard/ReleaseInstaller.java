package org.syntun.guard;

import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.provider.Settings;
import android.webkit.JavascriptInterface;
import android.webkit.WebView;
import androidx.core.content.FileProvider;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.URL;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.concurrent.atomic.AtomicBoolean;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;

final class ReleaseInstaller {
    private final Activity host;
    private final WebView view;
    private final AtomicBoolean running = new AtomicBoolean();
    private File pending;

    ReleaseInstaller(Activity host, WebView view) {
        this.host = host;
        this.view = view;
    }

    private void report(String text, boolean done) {
        host.runOnUiThread(() -> {
            if (!host.isDestroyed()) {
                view.evaluateJavascript("window.updateStatus(" + JSONObject.quote(text) + "," + done + ")", null);
            }
        });
    }

    private HttpsURLConnection download(long id, String token) throws IOException {
        URL url = new URL("https://api.github.com/repos/Syntun/Syntun-Change-Gaurd/releases/assets/" + id);
        for (int attempt = 0; attempt < 4; attempt++) {
            HttpsURLConnection connection = (HttpsURLConnection) url.openConnection();
            connection.setInstanceFollowRedirects(false);
            connection.setConnectTimeout(20000);
            connection.setReadTimeout(60000);
            connection.setRequestProperty("Accept", "application/octet-stream");
            connection.setRequestProperty("User-Agent", "SyntunChangeGuard");
            if (attempt == 0 && !token.isEmpty()) connection.setRequestProperty("Authorization", "Bearer " + token);
            int status = connection.getResponseCode();
            if (status == 200) return connection;
            String location = connection.getHeaderField("Location");
            connection.disconnect();
            if (status < 300 || status >= 400 || location == null) throw new IOException("Download failed");
            url = new URL(url, location);
            if (!"https".equals(url.getProtocol()) || !url.getHost().endsWith(".githubusercontent.com"))
                throw new IOException("Unexpected redirect");
        }
        throw new IOException("Too many redirects");
    }

    private void verifyPackage(File apk, String version) throws Exception {
        PackageManager manager = host.getPackageManager();
        PackageInfo current = manager.getPackageInfo(host.getPackageName(), PackageManager.GET_SIGNATURES);
        PackageInfo incoming = manager.getPackageArchiveInfo(apk.getPath(), PackageManager.GET_SIGNATURES);
        if (incoming == null || !host.getPackageName().equals(incoming.packageName)
                || !version.equals(incoming.versionName) || incoming.versionCode <= current.versionCode
                || incoming.signatures == null || incoming.signatures.length == 0
                || !Arrays.equals(incoming.signatures, current.signatures)) {
            throw new IOException("Package identity mismatch");
        }
    }

    @JavascriptInterface public void install(String id, String digest, String version, long size, String token) {
        if (!running.compareAndSet(false, true)) return;
        new Thread(() -> {
            File dir = new File(host.getCacheDir(), "updates");
            File apk = new File(dir, "Syntun.apk");
            try {
                if (!id.matches("[0-9]+") || !digest.matches("[a-f0-9]{64}") || size <= 0 || size > 1000000000L)
                    throw new IOException("Invalid asset");
                if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("Cache unavailable");
                MessageDigest hash = MessageDigest.getInstance("SHA-256");
                HttpsURLConnection conn = download(Long.parseLong(id), token);
                long total = 0;
                int shown = -1;
                try (InputStream input = conn.getInputStream(); FileOutputStream output = new FileOutputStream(apk)) {
                    byte[] buffer = new byte[65536];
                    int count;
                    while ((count = input.read(buffer)) != -1) {
                        total += count;
                        if (total > size) throw new IOException("Oversized download");
                        output.write(buffer, 0, count);
                        hash.update(buffer, 0, count);
                        int percent = (int)(total * 100 / size);
                        if (shown != percent) {
                            report("در حال دانلود " + percent + "٪", false);
                            shown = percent;
                        }
                    }
                } finally {
                    conn.disconnect();
                }
                StringBuilder hex = new StringBuilder();
                for (byte value : hash.digest()) hex.append(String.format(java.util.Locale.ROOT,"%02x", value & 255));
                if (total != size || !digest.equals(hex.toString())) throw new IOException("Checksum mismatch");
                verifyPackage(apk, version);
                host.runOnUiThread(() -> {
                    pending = apk;
                    openInstaller(true);
                });
            } catch (Exception failure) {
                apk.delete();
                running.set(false);
                report("دریافت یا تأیید فایل انجام نشد. اینترنت، دسترسی مخزن و فضای آزاد را بررسی کنید.", true);
            }
        }, "SyntunUpdate").start();
    }

    void openInstaller(boolean requestAccess) {
        if (pending == null) return;
        try {
            if (!host.getPackageManager().canRequestPackageInstalls()) {
                if (requestAccess) {
                    host.startActivityForResult(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                            Uri.parse("package:" + host.getPackageName())), 31);
                    return;
                }
                report("اجازهٔ نصب از سینتون داده نشد.", true);
            } else {
                Uri uri = FileProvider.getUriForFile(host, host.getPackageName() + ".updates", pending);
                Intent intent = new Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                host.startActivity(intent);
                report("فایل تأیید شد. نصب را در پنجرهٔ اندروید تأیید کنید.", true);
            }
        } catch (RuntimeException error) {
            report("باز کردن نصب‌کننده ممکن نشد. از صفحهٔ دانلود استفاده کنید.", true);
        }
        pending = null;
        running.set(false);
    }
}
