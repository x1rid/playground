using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Playground.Security
{
    public sealed class SessionEntry
    {
        public string SessionId { get; set; }
        public string CsrfToken { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime ExpiresUtc { get; set; }
        public bool Revoked { get; set; }
    }

    public sealed class SessionManager
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, SessionEntry> _sessions = new Dictionary<string, SessionEntry>(StringComparer.Ordinal);
        private readonly TimeSpan _ttl;

        public SessionManager(TimeSpan ttl)
        {
            _ttl = ttl;
        }

        private static string NewOpaqueToken()
        {
            byte[] buf = new byte[32];
            using (var rng = new RNGCryptoServiceProvider())
                rng.GetBytes(buf);
            return Convert.ToBase64String(buf).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            byte[] ba = Encoding.UTF8.GetBytes(a);
            byte[] bb = Encoding.UTF8.GetBytes(b);
            if (ba.Length != bb.Length) return false;
            int diff = 0;
            for (int i = 0; i < ba.Length; i++) diff |= ba[i] ^ bb[i];
            return diff == 0;
        }

        public SessionEntry CreateSession(DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            var entry = new SessionEntry
            {
                SessionId = NewOpaqueToken(),
                CsrfToken = NewOpaqueToken(),
                CreatedUtc = now,
                ExpiresUtc = now.Add(_ttl),
                Revoked = false
            };
            lock (_gate) _sessions[entry.SessionId] = entry;
            return entry;
        }

        public List<SessionEntry> SnapshotActiveSessions(DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            var result = new List<SessionEntry>();
            lock (_gate)
            {
                foreach (var e in _sessions.Values)
                {
                    if (e.Revoked || now >= e.ExpiresUtc) continue;
                    result.Add(new SessionEntry { SessionId = e.SessionId, CsrfToken = e.CsrfToken, CreatedUtc = e.CreatedUtc, ExpiresUtc = e.ExpiresUtc, Revoked = false });
                }
            }
            return result;
        }

        public void RestoreSession(SessionEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.SessionId) || entry.SessionId.Length < 40 ||
                string.IsNullOrWhiteSpace(entry.CsrfToken) || entry.CsrfToken.Length < 40 || entry.ExpiresUtc <= DateTime.UtcNow)
                return;
            entry.Revoked = false;
            lock (_gate) _sessions[entry.SessionId] = entry;
        }

        public SessionEntry ValidateSession(string sessionId, DateTime? nowUtc = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || sessionId.Length < 40) return null;
            DateTime now = nowUtc ?? DateTime.UtcNow;
            lock (_gate)
            {
                SessionEntry e;
                if (!_sessions.TryGetValue(sessionId, out e)) return null;
                if (e.Revoked || now >= e.ExpiresUtc) return null;
                return e;
            }
        }

        public bool ValidateCsrfToken(string sessionId, string csrfToken, DateTime? nowUtc = null)
        {
            if (string.IsNullOrEmpty(csrfToken)) return false;
            SessionEntry e = ValidateSession(sessionId, nowUtc);
            if (e == null) return false;
            return FixedTimeEquals(e.CsrfToken, csrfToken);
        }

        public SessionEntry RotateSession(string oldSessionId, DateTime? nowUtc = null)
        {
            lock (_gate)
            {
                SessionEntry old;
                if (oldSessionId != null && _sessions.TryGetValue(oldSessionId, out old))
                    old.Revoked = true;
            }
            return CreateSession(nowUtc);
        }

        public bool RevokeSession(string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId)) return false;
            lock (_gate)
            {
                SessionEntry e;
                if (!_sessions.TryGetValue(sessionId, out e)) return false;
                e.Revoked = true;
                return true;
            }
        }

        public void RevokeAllSessions()
        {
            lock (_gate)
            {
                foreach (var kv in _sessions) kv.Value.Revoked = true;
            }
        }

        public int ExpireSessions(DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            int removed = 0;
            lock (_gate)
            {
                var keys = new List<string>();
                foreach (var kv in _sessions)
                    if (kv.Value.Revoked || now >= kv.Value.ExpiresUtc) keys.Add(kv.Key);
                foreach (var k in keys) { _sessions.Remove(k); removed++; }
            }
            return removed;
        }
    }
}
