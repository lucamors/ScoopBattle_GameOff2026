using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.Networking;

namespace ScoopBattle.Online
{
    /// <summary>Row inserted into public.team_snapshots (field names match the columns).</summary>
    [Serializable]
    public class SnapshotRow
    {
        public string run_id;
        public string build_version;
        public int day;
        public int wins;
        public int lives;
        public string display_name;
        public List<OpponentScoop> scoops;
    }

    /// <summary>Minimal Supabase REST client: anonymous auth, snapshot upload, opponent RPC.
    /// Every call fails silently (warning only): the game must always work offline.</summary>
    public class SupabaseClient : MonoBehaviour
    {
        const string RefreshTokenKey = "online.refreshToken";
        const int TimeoutSeconds = 10;

        string accessToken;
        float accessTokenExpiresAt;
        bool authInProgress;

        public bool IsSignedIn => !string.IsNullOrEmpty(accessToken) && Time.realtimeSinceStartup < accessTokenExpiresAt;

        [Serializable] class AuthResponse { public string access_token; public string refresh_token; public int expires_in; }
        [Serializable] class RefreshRequest { public string refresh_token; }
        [Serializable] class OpponentRequest { public string p_build_version; public int p_day; public int p_wins; }

        void Start()
        {
            if (OnlineConfig.Enabled) StartCoroutine(EnsureAuth());
        }

        // ---------- Public API ----------

        public void UploadSnapshot(SnapshotRow row)
        {
            if (OnlineConfig.Enabled) StartCoroutine(UploadRoutine(row));
        }

        /// <summary>Calls back with a player/bot team, or null on failure / empty pool.</summary>
        public void FetchOpponent(int day, int wins, Action<OpponentTeam> done)
        {
            if (OnlineConfig.Enabled) StartCoroutine(FetchRoutine(day, wins, done));
            else done(null);
        }

        // ---------- Auth ----------

        IEnumerator EnsureAuth()
        {
            while (authInProgress) yield return null;
            if (IsSignedIn) yield break;

            authInProgress = true;
            try
            {
                string refresh = PlayerPrefs.GetString(RefreshTokenKey, "");
                if (!string.IsNullOrEmpty(refresh))
                    yield return Authenticate("token?grant_type=refresh_token",
                        JsonUtility.ToJson(new RefreshRequest { refresh_token = refresh }));

                // NOTE: refresh token missing/revoked -> new anonymous user.
                if (!IsSignedIn)
                    yield return Authenticate("signup", "{\"data\":{}}");
            }
            finally
            {
                authInProgress = false;
            }
        }

        IEnumerator Authenticate(string path, string body)
        {
            using (var req = Post(OnlineConfig.Url + "/auth/v1/" + path, body, false))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[Online] Auth '{path}' failed ({req.responseCode}): {req.error} {req.downloadHandler?.text}");
                    yield break;
                }

                AuthResponse res = Parse<AuthResponse>(req.downloadHandler.text);
                if (res == null || string.IsNullOrEmpty(res.access_token)) yield break;

                accessToken = res.access_token;
                accessTokenExpiresAt = Time.realtimeSinceStartup + Mathf.Max(120, res.expires_in) - 60f;
                PlayerPrefs.SetString(RefreshTokenKey, res.refresh_token);
                PlayerPrefs.Save();
            }
        }

        // ---------- Requests ----------

        IEnumerator UploadRoutine(SnapshotRow row)
        {
            string json = JsonUtility.ToJson(row);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                yield return EnsureAuth();
                if (!IsSignedIn) yield break;

                using (var req = Post(OnlineConfig.Url + "/rest/v1/team_snapshots", json, true))
                {
                    req.SetRequestHeader("Prefer", "return=minimal");
                    yield return req.SendWebRequest();

                    if (req.result == UnityWebRequest.Result.Success) yield break;
                    if (req.responseCode == 409) yield break;   // already uploaded for this run/day

                    Debug.LogWarning($"[Online] Snapshot upload failed ({req.responseCode}): {req.error} {req.downloadHandler?.text}");
                    if (req.responseCode == 401) accessToken = null;   // expired token: re-auth and retry
                    else if (req.result != UnityWebRequest.Result.ConnectionError) yield break;   // rejected: retrying won't help
                }
            }
        }

        IEnumerator FetchRoutine(int day, int wins, Action<OpponentTeam> done)
        {
            yield return EnsureAuth();
            if (!IsSignedIn)
            {
                done(null);
                yield break;
            }

            string body = JsonUtility.ToJson(new OpponentRequest
            {
                p_build_version = OnlineConfig.DataVersion,
                p_day = day,
                p_wins = wins
            });

            OpponentTeam team = null;
            using (var req = Post(OnlineConfig.Url + "/rest/v1/rpc/get_opponent", body, true))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    string text = req.downloadHandler.text;
                    if (!string.IsNullOrEmpty(text) && text != "null") team = Parse<OpponentTeam>(text);
                }
                else
                {
                    Debug.LogWarning($"[Online] get_opponent failed ({req.responseCode}): {req.error} {req.downloadHandler?.text}");
                    if (req.responseCode == 401) accessToken = null;
                }
            }
            done(team);
        }

        // ---------- Helpers ----------

        UnityWebRequest Post(string url, string json, bool authorized)
        {
            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = TimeoutSeconds
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("apikey", OnlineConfig.PublishableKey);
            if (authorized) req.SetRequestHeader("Authorization", "Bearer " + accessToken);
            return req;
        }

        static T Parse<T>(string json) where T : class
        {
            try
            {
                return JsonUtility.FromJson<T>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Online] Bad JSON for {typeof(T).Name}: {e.Message}");
                return null;
            }
        }
    }
}
