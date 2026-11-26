// PMK app_process runner for the bundled DFRoot APK (Root 2's install-free fallback).
//
// Built into exploits/payloads/dfroot/pmk-dfrunner.dex with the toolchain already on the build PC:
//   JAVA_HOME=.toolchain\jdk-21.0.13+9
//   javac --release 8 -cp .toolchain\sdk\platforms\android-37.0\android.jar -d out Main.java
//   d8.bat --min-api 34 --output du out\com\pmk\dfrunner\*.class
//
// The dex is pinned by SHA-256 in exploits/manifest.json (RunnerDexSha256) and by integrity.json;
// after any rebuild, update that hash (and the regression's dex-version check, if d8 changes it).
// It is only started after every install path was refused, and only when its probe answers.
package com.pmk.dfrunner;

import android.content.Context;
import android.content.ContextWrapper;
import android.content.pm.ApplicationInfo;
import android.os.Looper;

import java.io.File;
import java.lang.reflect.InvocationHandler;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;

/**
 * Runs the pinned DFRoot APK's exploit class without installing the APK.
 *
 * `app_process` is given the APK's classes*.dex files on CLASSPATH; the exploit class wants a
 * Context for its staging directory, so the system Context is wrapped with one that reports
 * /data/local/tmp (where the caller pushed the payloads) as data/native library dir.
 */
public final class Main {
    private static final class Staging extends ContextWrapper {
        private final String tmp;
        private final String apk;

        Staging(Context base, String tmp, String apk) {
            super(base);
            this.tmp = tmp;
            this.apk = apk;
        }

        @Override public File getFilesDir() { return new File(tmp, "files"); }
        @Override public File getCacheDir() { return new File(tmp, "files"); }
        @Override public File getNoBackupFilesDir() { return new File(tmp, "files"); }
        @Override public String getPackageName() { return "df.root"; }
        @Override public Context getApplicationContext() { return this; }

        @Override public ApplicationInfo getApplicationInfo() {
            ApplicationInfo info = new ApplicationInfo();
            info.packageName = "df.root";
            info.sourceDir = apk;
            info.publicSourceDir = apk;
            info.nativeLibraryDir = tmp;
            info.dataDir = tmp;
            info.deviceProtectedDataDir = new File(tmp, "files").getAbsolutePath();
            return info;
        }
    }

    public static void main(String[] args) {
        String apk = null;
        String tmp = "/data/local/tmp";
        boolean probe = false;
        try {
            for (int i = 0; i < args.length; i++) {
                if ("--apk".equals(args[i]) && i + 1 < args.length) apk = args[++i];
                else if ("--tmp".equals(args[i]) && i + 1 < args.length) tmp = args[++i];
                else if ("--probe".equals(args[i])) probe = true;
            }
            Looper.prepareMainLooper();
            Class<?> at = Class.forName("android.app.ActivityThread");
            Object thread = at.getMethod("systemMain").invoke(null);
            Context base = (Context) at.getMethod("getSystemContext").invoke(thread);
            Context staging = new Staging(base, tmp, apk == null ? "" : apk);

            ClassLoader loader = Main.class.getClassLoader();
            Class<?> runner = Class.forName("df.root.ExploitRunner", true, loader);
            Object instance = runner.getConstructor().newInstance();
            if (probe) {
                Method abi = runner.getMethod("getSystemProperty", String.class, String.class);
                Object value = abi.invoke(instance, "ro.product.cpu.abi", "");
                System.out.println("PMK_DFRUNNER_OK abi=" + value);
                return;
            }

            Class<?> reporter = Class.forName("df.root.IReporter", true, loader);
            InvocationHandler quiet = (Object proxy, Method method, Object[] callArgs) -> {
                Class<?> type = method.getReturnType();
                if (type == int.class) return 0;
                if (type == long.class) return 0L;
                if (type == boolean.class) return Boolean.FALSE;
                return null;
            };
            Object listener = Proxy.newProxyInstance(loader, new Class<?>[] { reporter }, quiet);
            Method run = runner.getMethod("run", Context.class, reporter);
            Object code = run.invoke(instance, staging, listener);
            System.out.println("PMK_DFRUNNER_EXIT " + code);
        } catch (Throwable error) {
            Throwable cause = error.getCause() != null ? error.getCause() : error;
            System.out.println("PMK_DFRUNNER_FAIL " + cause);
            cause.printStackTrace(System.out);
        }
    }
}
