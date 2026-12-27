using System;
using System.Buffers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    internal static class OnlineRequest
    {
        static readonly string SocketOrigin = "wss://" + new Uri(OnlineAuthorityRelease.Endpoint).Authority;

        // Only the configured coordinator can receive production match credentials.
        // Keep the separate Cloud Code permission diagnostic confined to test builds.
        internal static void CheckDestination(string url, bool socket)
        {
            if (string.IsNullOrEmpty(url)) throw new ArgumentException("online-origin-required");
            if (socket)
            {
                if (url.StartsWith(SocketOrigin + "/v2/match/socket?", StringComparison.Ordinal)) return;
            }
            else
            {
                if (url.StartsWith(OnlineAuthorityRelease.Endpoint + "/v2/match/", StringComparison.Ordinal)) return;
#if (UNITY_ANDROID && DEVELOPMENT_BUILD) || UNITY_EDITOR
                if (url.StartsWith("https://cloud-code.services.api.unity.com/v1/projects/", StringComparison.Ordinal)) return;
#endif
            }
            throw new ArgumentException("online-origin-required");
        }

        // Called on Unity's thread. A timer may cancel from a worker, so the callback
        // only signals the waiter. Abort and handler disposal stay on Unity's thread.
        internal static async Task SendAsync(UnityWebRequest request, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            request.redirectLimit = 0;
            var operation = request.SendWebRequest();
            if (!operation.isDone)
            {
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Finished(AsyncOperation _) => done.TrySetResult(true);
                operation.completed += Finished;
                try
                {
                    using (cancel.Register(state => ((TaskCompletionSource<bool>)state).TrySetCanceled(), done))
                    {
                        if (operation.isDone) done.TrySetResult(true);
                        await done.Task;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Abort can return a frame before native I/O has stopped. Keep the
                    // download handler alive until Unity has finished using its buffer.
                    if (!operation.isDone)
                    {
                        var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        void Aborted(AsyncOperation _) => stopped.TrySetResult(true);
                        operation.completed += Aborted;
                        try
                        {
                            request.Abort();
                            if (!operation.isDone) await stopped.Task;
                        }
                        finally { operation.completed -= Aborted; }
                    }
                    cancel.ThrowIfCancellationRequested();
                    throw;
                }
                finally { operation.completed -= Finished; }
            }
            cancel.ThrowIfCancellationRequested();
        }
    }

    // The logical byte limit belongs to the protocol, never to the pool bucket.
    // Do not reserve an entire snapshot's maximum size for a short acknowledgement.
    internal sealed class OnlineResponseBytes : IDisposable
    {
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        readonly int limit;
        byte[] buffer;
        int count;
        bool disposed;
        internal bool Exceeded { get; private set; }

        internal OnlineResponseBytes(int max)
        {
            if (max < 1) throw new ArgumentOutOfRangeException(nameof(max));
            limit = max;
        }

        internal bool Append(byte[] data, int length)
        {
            if (disposed) throw new ObjectDisposedException(nameof(OnlineResponseBytes));
            if (Exceeded || data == null || length < 0 || length > data.Length || length > limit - count)
            {
                Exceeded = true;
                return false;
            }
            if (length == 0) return true;
            int required = count + length;
            if (buffer == null || required > buffer.Length)
            {
                int target = buffer == null ? Math.Min(4096, limit) :
                    buffer.Length > limit / 2 ? limit : buffer.Length * 2;
                var grown = ArrayPool<byte>.Shared.Rent(Math.Max(target, required));
                if (buffer != null)
                {
                    Buffer.BlockCopy(buffer, 0, grown, 0, count);
                    ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
                }
                buffer = grown;
            }
            Buffer.BlockCopy(data, 0, buffer, count, length);
            count = required;
            return true;
        }

        internal string Text
        {
            get
            {
                if (disposed) throw new ObjectDisposedException(nameof(OnlineResponseBytes));
                if (Exceeded) throw new InvalidOperationException("online-response-limit");
                return count == 0 ? string.Empty : StrictUtf8.GetString(buffer, 0, count);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (buffer != null) ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            buffer = null;
        }
    }

    internal sealed class OnlineResponseBody : DownloadHandlerScript
    {
        readonly OnlineResponseBytes bytes;
        internal OnlineResponseBody(int max) : base(new byte[Math.Min(4096, max)])
        {
            bytes = new OnlineResponseBytes(max);
        }
        internal bool Exceeded => bytes.Exceeded;
        internal string Text => bytes.Text;
        protected override bool ReceiveData(byte[] data, int length) => bytes.Append(data, length);
        public override void Dispose()
        {
            try { base.Dispose(); }
            finally { bytes?.Dispose(); }
        }
    }
}
