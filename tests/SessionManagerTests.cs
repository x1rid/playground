using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Playground.Security;

class SessionManagerTests
{
    static int passed = 0;
    static int failed = 0;

    static void Check(string name, bool cond)
    {
        if (cond) { passed++; Console.WriteLine("PASS: " + name); }
        else { failed++; Console.WriteLine("FAIL: " + name); }
    }

    static int Main()
    {
        var sm = new SessionManager(TimeSpan.FromMinutes(10));
        var t0 = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc);

        var s1 = sm.CreateSession(t0);
        Check("1. Create one session", s1 != null && s1.SessionId.Length >= 43 && s1.CsrfToken.Length >= 43);

        var s2 = sm.CreateSession(t0);
        Check("2. Distinct session IDs", s1.SessionId != s2.SessionId);
        Check("3. Distinct CSRF tokens", s1.CsrfToken != s2.CsrfToken);
        Check("4. Validate valid session", sm.ValidateSession(s1.SessionId, t0) != null);
        Check("5. Reject unknown session", sm.ValidateSession(new string('A', 43), t0) == null);
        Check("6. Reject malformed session ID", sm.ValidateSession("bad", t0) == null);
        Check("7. Reject null/empty IDs", sm.ValidateSession(null, t0) == null && sm.ValidateSession("", t0) == null);
        Check("8. Reject expired session", sm.ValidateSession(s1.SessionId, t0.AddMinutes(11)) == null);
        Check("9. Expiration boundary (now == ExpiresUtc)", sm.ValidateSession(s1.SessionId, t0.AddMinutes(10)) == null);
        Check("10. Valid CSRF accepted", sm.ValidateCsrfToken(s1.SessionId, s1.CsrfToken, t0));
        Check("11. Cross-session CSRF rejected", !sm.ValidateCsrfToken(s1.SessionId, s2.CsrfToken, t0));
        Check("12. Missing/invalid CSRF rejected", !sm.ValidateCsrfToken(s1.SessionId, null, t0) && !sm.ValidateCsrfToken(s1.SessionId, "bad", t0));

        var s3 = sm.RotateSession(s1.SessionId, t0);
        Check("13. Rotate yields new ID & CSRF", s3.SessionId != s1.SessionId && s3.CsrfToken != s1.CsrfToken);
        Check("14. Old ID rejected after rotation", sm.ValidateSession(s1.SessionId, t0) == null);
        Check("15. Old CSRF rejected after rotation", !sm.ValidateCsrfToken(s1.SessionId, s1.CsrfToken, t0));

        Check("16. Revoke session immediately invalid", sm.RevokeSession(s2.SessionId) && sm.ValidateSession(s2.SessionId, t0) == null);

        var ids = new HashSet<string>();
        var gate = new object();
        Parallel.For(0, 50, i =>
        {
            var s = sm.CreateSession(t0);
            lock (gate) ids.Add(s.SessionId);
        });
        Check("17. Concurrent creation (50 unique IDs)", ids.Count == 50);

        var s4 = sm.CreateSession(t0);
        bool revoked = sm.RevokeSession(s4.SessionId);
        Check("18. Validation after revocation rejected", revoked && sm.ValidateSession(s4.SessionId, t0) == null);

        Console.WriteLine("SUMMARY: passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
