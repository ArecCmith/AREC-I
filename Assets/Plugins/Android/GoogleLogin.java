package com.arec.survival.auth;

import android.app.Activity;
import android.os.CancellationSignal;
import android.util.Log;

import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.GetCredentialProviderConfigurationException;
import androidx.credentials.exceptions.NoCredentialException;

import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import com.unity3d.player.UnityPlayer;

import java.util.concurrent.Executor;

// Google akkaunt tanlash oynasi. Javob CloudSave.cs ga yuboriladi:
// OnGoogleToken(token) yoki OnGoogleError("KOD|tushuntirish")
public final class GoogleLogin {
    private static final String TAG = "GoogleLogin";

    private GoogleLogin() { }

    public static void signIn(final Activity activity, final String webClientId, final String target) {
        final Executor ui = new Executor() {
            @Override public void execute(Runnable r) { activity.runOnUiThread(r); }
        };
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    GetSignInWithGoogleOption option = new GetSignInWithGoogleOption.Builder(webClientId).build();
                    GetCredentialRequest request = new GetCredentialRequest.Builder().addCredentialOption(option).build();
                    CredentialManager.create(activity).getCredentialAsync(activity, request, new CancellationSignal(), ui,
                        new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override public void onResult(GetCredentialResponse result) { done(result, target); }

                            @Override public void onError(GetCredentialException e) { fail(e, target); }
                        });
                } catch (Throwable e) {
                    Log.w(TAG, "signIn", e);
                    UnityPlayer.UnitySendMessage(target, "OnGoogleError", "ERROR|" + e.getMessage());
                }
            }
        });
    }

    private static void done(GetCredentialResponse result, String target) {
        try {
            Credential c = result.getCredential();
            if (c instanceof CustomCredential && c.getType().contains("GOOGLE_ID_TOKEN")) {
                String token = GoogleIdTokenCredential.createFrom(c.getData()).getIdToken();
                UnityPlayer.UnitySendMessage(target, "OnGoogleToken", token);
                return;
            }
            UnityPlayer.UnitySendMessage(target, "OnGoogleError", "ERROR|" + c.getType());
        } catch (Throwable e) {
            Log.w(TAG, "done", e);
            UnityPlayer.UnitySendMessage(target, "OnGoogleError", "ERROR|" + e.getMessage());
        }
    }

    private static void fail(GetCredentialException e, String target) {
        Log.w(TAG, "fail", e);
        String code = e instanceof GetCredentialCancellationException ? "CANCEL"
                    : e instanceof NoCredentialException ? "NOACCOUNT"
                    : e instanceof GetCredentialProviderConfigurationException ? "NOPLAY" : "ERROR";
        UnityPlayer.UnitySendMessage(target, "OnGoogleError", code + "|" + e.getMessage());
    }

    // keyingi safar akkaunt qaytadan so'ralsin
    public static void signOut(final Activity activity) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    Executor ui = new Executor() {
                        @Override public void execute(Runnable r) { activity.runOnUiThread(r); }
                    };
                    CredentialManager.create(activity).clearCredentialStateAsync(new ClearCredentialStateRequest(), new CancellationSignal(), ui,
                        new CredentialManagerCallback<Void, ClearCredentialException>() {
                            @Override public void onResult(Void v) { }

                            @Override public void onError(ClearCredentialException e) { Log.w(TAG, "signOut", e); }
                        });
                } catch (Throwable e) {
                    Log.w(TAG, "signOut", e);
                }
            }
        });
    }
}
