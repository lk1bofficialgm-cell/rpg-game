// fetch() for online.ts: one POST with a JSON body, on UnityWebRequest (works on desktop and WebGL).
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace Embervale
{
    public class NetResponse
    {
        /// <summary>True for HTTP 200-299.</summary>
        public bool ok;
        /// <summary>The HTTP status; 0 when the server could not be reached at all.</summary>
        public int status;
        /// <summary>The response body ("" when there is none).</summary>
        public string text = "";
    }

    public static class Net
    {
        /// <summary>
        /// POST `body` to `url`. Never throws: a network failure gives ok = false, status = 0.
        /// "Content-Type: application/json" is sent unless `headers` has its own.
        /// </summary>
        public static Task<NetResponse> postJson(string url, Dictionary<string, string> headers, string body)
        {
            var tcs = new TaskCompletionSource<NetResponse>();
            UnityWebRequest req = null;
            try
            {
                req = new UnityWebRequest(url, "POST");
                byte[] bytes = Encoding.UTF8.GetBytes(body ?? "");
                if (bytes.Length > 0) req.uploadHandler = new UploadHandlerRaw(bytes);
                req.downloadHandler = new DownloadHandlerBuffer();
                bool hasType = false;
                if (headers != null)
                    foreach (var kv in headers)
                    {
                        if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)) hasType = true;
                        req.SetRequestHeader(kv.Key, kv.Value);
                    }
                if (!hasType) req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 30;
                var op = req.SendWebRequest();
                var sent = req;
                op.completed += (_) =>
                {
                    var r = new NetResponse();
                    try
                    {
                        bool reached = sent.result != UnityWebRequest.Result.ConnectionError && sent.result != UnityWebRequest.Result.DataProcessingError;
                        r.status = reached ? (int)sent.responseCode : 0;
                        r.ok = r.status >= 200 && r.status < 300;
                        r.text = sent.downloadHandler != null ? (sent.downloadHandler.text ?? "") : "";
                    }
                    catch (Exception) { r.ok = false; r.status = 0; r.text = ""; }
                    try { sent.Dispose(); } catch (Exception) { }
                    tcs.TrySetResult(r);
                };
            }
            catch (Exception)
            {
                try { if (req != null) req.Dispose(); } catch (Exception) { }
                tcs.TrySetResult(new NetResponse { ok = false, status = 0, text = "" });
            }
            return tcs.Task;
        }
    }
}
