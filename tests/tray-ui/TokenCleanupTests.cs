using ZeroIDE.Mcp;

// Settings → Access: «Delete inactive (N)» for tokens and OAuth connections, and automatic token cleanup.
// AccessStore keeps tokens.json and oauth.json next to the program, so the checks use the files next to the test
// program and put back whatever was there before.
internal static partial class TrayUiTests
{
    static void TokenCleanup(string temp)
    {
        I18n.CurrentLanguage = "ru";
        string tokPath = AccessStore.GetTokensPath(), oauthPath = AccessStore.GetOAuthPath();
        string? tokBefore = File.Exists(tokPath) ? File.ReadAllText(tokPath) : null;
        string? oauthBefore = File.Exists(oauthPath) ? File.ReadAllText(oauthPath) : null;
        try
        {
            DateTime now = DateTime.UtcNow;
            static string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            TokenEntry Tok(string id, string source = "manual", DateTime? expires = null, bool revoked = false, DateTime? revokedAt = null,
                int? max = null, int used = 0, DateTime? lastUsed = null, string? family = null) => new()
            {
                Id = id, Label = id, Hash = id + "-hash", Source = source, FamilyId = family, CreatedAt = Iso(now.AddDays(-60)),
                ExpiresAt = expires is DateTime e ? Iso(e) : null, Revoked = revoked, RevokedAt = revokedAt is DateTime r ? Iso(r) : null,
                MaxRequests = max, UsedRequests = used, LastUsedAt = lastUsed is DateTime u ? Iso(u) : null,
            };
            void Seed()
            {
                AccessStore.SaveTokens(new TokensRegistry
                {
                    Tokens =
                    {
                        Tok("active"),                                                   // never expires
                        Tok("active_soon", expires: now.AddDays(3)),
                        Tok("expired_old", expires: now.AddDays(-10)),
                        Tok("expired_new", expires: now.AddDays(-2)),
                        Tok("revoked_old", revoked: true, revokedAt: now.AddDays(-9)),
                        Tok("revoked_legacy", revoked: true),                            // revoked by an older version: no revokedAt
                        Tok("exhausted_old", max: 5, used: 5, lastUsed: now.AddDays(-8)),
                        Tok("oauth_live", "oauth", expires: now.AddMinutes(40), family: "fam_live"),
                        Tok("oauth_spent", "oauth", expires: now.AddHours(-3), family: "fam_live"),
                        Tok("oauth_just_spent", "oauth", expires: now.AddMinutes(-20), family: "fam_live"),
                        Tok("oauth_dead_family", "oauth", expires: now.AddDays(-20), family: "fam_dead"),
                    },
                });
                AccessStore.SaveOAuth(new OAuthStore
                {
                    Clients =
                    {
                        new() { ClientId = "cl_live", ClientName = "Live", CreatedAt = Iso(now.AddDays(-30)) },
                        new() { ClientId = "cl_dead", ClientName = "Dead", CreatedAt = Iso(now.AddDays(-30)) },
                        new() { ClientId = "cl_orphan_old", ClientName = "Orphan", CreatedAt = Iso(now.AddDays(-3)) },
                        new() { ClientId = "cl_orphan_new", ClientName = "Fresh", CreatedAt = Iso(now.AddHours(-2)) },
                    },
                    Families =
                    {
                        new() { Id = "fam_live", ClientId = "cl_live", CreatedAt = Iso(now.AddDays(-30)), ExpiresAt = Iso(now.AddDays(20)) },
                        new() { Id = "fam_dead", ClientId = "cl_dead", CreatedAt = Iso(now.AddDays(-30)), Revoked = true, RevokedAt = Iso(now.AddDays(-10)) },
                        new() { Id = "fam_off_recent", ClientId = "cl_live", CreatedAt = Iso(now.AddDays(-5)), Revoked = true, RevokedAt = Iso(now.AddDays(-1)) },
                    },
                });
            }
            string Ids() => string.Join(",", AccessStore.LoadTokens().Tokens.Select(t => t.Id));
            string Families() => string.Join(",", AccessStore.LoadOAuth().Families.Select(f => f.Id));
            string Clients() => string.Join(",", AccessStore.LoadOAuth().Clients.Select(c => c.ClientId));

            // What counts as inactive: revoked, expired or out of requests; personal and OAuth alike.
            Seed();
            var sum = AccessStore.SummarizeInactiveTokens(AccessStore.LoadTokens(), now);
            Check(sum == new AccessStore.InactiveSummary(8, 2, 5, 1, 3) && AccessStore.CountInactiveFamilies(AccessStore.LoadOAuth(), now) == 2,
                "token cleanup: expired, revoked and out-of-requests tokens count as inactive, OAuth ones counted apart; disconnected OAuth connections count as inactive [" + sum + "]");

            // «Delete inactive (N)»: everything that no longer works goes at once, the rest stays.
            int removed = AccessStore.DeleteInactiveTokens();
            Check(removed == 8 && Ids() == "active,active_soon,oauth_live", "«Delete inactive» deletes every token that no longer works and keeps the active ones [" + Ids() + "]");

            Seed();
            int famRemoved = AccessStore.DeleteInactiveOAuthFamilies();
            Check(famRemoved == 2 && Families() == "fam_live" && Clients() == "cl_live,cl_orphan_old,cl_orphan_new" && !Ids().Contains("oauth_dead_family") && Ids().Contains("oauth_spent"),
                "«Delete inactive» for OAuth deletes disconnected and expired connections with their access tokens and the client left without connections [" + Families() + " / " + Clients() + "]");

            // Automatic cleanup with 7 days: only what stopped working long enough ago; spent OAuth access tokens after an hour.
            Seed();
            var auto = AccessStore.AutoCleanup(personal: true, oauth: true, keepDays: 7, now);
            var legacy = AccessStore.LoadTokens().Tokens.FirstOrDefault(t => t.Id == "revoked_legacy");
            Check(auto == new AccessStore.CleanupResult(3, 1, 1, 1)
                && Ids() == "active,active_soon,expired_new,revoked_legacy,oauth_live,oauth_just_spent"
                && Families() == "fam_live,fam_off_recent" && Clients() == "cl_live,cl_orphan_new"
                && legacy != null && !string.IsNullOrEmpty(legacy.RevokedAt),
                "automatic cleanup keeps tokens for the chosen days, spent OAuth access tokens for an hour, recent OAuth connections and fresh clients; a token revoked by an older version starts its keeping time now [" + auto + "; " + Ids() + " / " + Families() + " / " + Clients() + "]");

            // «Delete at once» for personal tokens only: OAuth is left alone.
            var atOnce = AccessStore.AutoCleanup(personal: true, oauth: false, keepDays: 0, now.AddSeconds(1));
            Check(atOnce == new AccessStore.CleanupResult(2, 0, 0, 0) && Ids() == "active,active_soon,oauth_live,oauth_just_spent" && Families() == "fam_live,fam_off_recent",
                "automatic cleanup with «delete at once» removes inactive personal tokens right away and does not touch OAuth while its switch is off [" + atOnce + "; " + Ids() + "]");

            Seed();
            string tokRaw = File.ReadAllText(tokPath);
            Check(AccessStore.AutoCleanup(false, false, 0, now) == AccessStore.CleanupResult.None && File.ReadAllText(tokPath) == tokRaw,
                "automatic cleanup with both switches off changes nothing");

            // Revoking stamps the time, enabling clears it.
            AccessStore.RevokeToken("active");
            bool stamped = !string.IsNullOrEmpty(AccessStore.LoadTokens().Tokens.First(t => t.Id == "active").RevokedAt);
            AccessStore.EnableToken("active");
            Check(stamped && AccessStore.LoadTokens().Tokens.First(t => t.Id == "active").RevokedAt == null, "revoking a token records when, enabling it clears that");

            // Settings → Access: the buttons and the card.
            Seed();
            string root = Path.Combine(temp, "token-cleanup"); Directory.CreateDirectory(root);
            var ctx = FakeTray(root); Set(ctx, "_cfgPath", Path.Combine(root, "config.json")); // SaveConfig writes there, not into the current folder
            using var form = new SettingsForm(ctx, "access");
            string asked = "";
            form.ConfirmDeleteInactiveForTests = text => { asked = text; return false; };
            // Zones exist only for what is on screen: scroll down step by step until the zone shows, and stay there.
            bool Reach(string zone)
            {
                for (int scroll = 0; scroll <= 3000; scroll += 60)
                {
                    form.PaintForTests(scroll);
                    if (form.ZoneIdsForTests.Contains(zone)) return true;
                }
                return false;
            }
            bool drawn = new[] { "tokclean_personal", "tokclean_oauth", "tokclean_keep", "tokclean_now", "tok_del_inactive", "fam_del_inactive" }.All(Reach);
            string png = Path.Combine(temp, "settings-access-cleanup-ru.png");
            form.RenderPreviewToFile(png, "access");
            using (var picture = new Bitmap(png)) Save(picture, "settings-access-cleanup-ru");

            Reach("tok_del_inactive");
            form.InvokeZoneForTests("tok_del_inactive");
            bool declinedKeeps = asked.Contains("(8)") && asked.Contains("истёкшие: 5") && asked.Contains("отозванные: 2") && asked.Contains("исчерпанным лимитом: 1")
                && asked.Contains("Из них 3") && AccessStore.LoadTokens().Tokens.Count == 11;
            form.ConfirmDeleteInactiveForTests = text => { asked = text; return true; };
            form.InvokeZoneForTests("tok_del_inactive");
            bool agreedDeletes = Ids() == "active,active_soon,oauth_live";
            bool buttonGone = !Reach("tok_del_inactive");
            Reach("fam_del_inactive");
            form.InvokeZoneForTests("fam_del_inactive");
            bool famGone = asked.Contains("OAuth (2)") && Families() == "fam_live";
            Check(drawn && declinedKeeps && agreedDeletes && buttonGone && famGone,
                "Settings → Access: «Delete inactive (N)» for tokens and OAuth connections asks first with the counts, deletes only on «Yes» and disappears when nothing is left; the automatic cleanup card has its switches, keeping time and «Clean up now»"
                + $" [drawn {drawn}, declined {declinedKeeps}, agreed {agreedDeletes}, gone {buttonGone}, oauth {famGone}]");

            bool before = ctx.Config.TokenCleanupEnabled;
            Reach("tokclean_personal");
            form.InvokeZoneForTests("tokclean_personal");
            Check(before && !ctx.Config.TokenCleanupEnabled && ctx.LastTokenCleanupAt != null, "the switch turns automatic cleanup of personal tokens off and runs cleanup with the new settings");
        }
        finally
        {
            if (tokBefore != null) File.WriteAllText(tokPath, tokBefore); else File.Delete(tokPath);
            if (oauthBefore != null) File.WriteAllText(oauthPath, oauthBefore); else File.Delete(oauthPath);
        }
    }
}
