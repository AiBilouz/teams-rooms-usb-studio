using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TeamsRoomsUsbStudio
{
    public static class M365OnboardingEngine
    {
        public const string GraphPublicClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
        public const string DefaultGraphScopes = "https://graph.microsoft.com/User.ReadWrite.All https://graph.microsoft.com/Directory.ReadWrite.All https://graph.microsoft.com/Organization.Read.All https://graph.microsoft.com/Calendars.ReadWrite offline_access";

        public static async Task<M365DeviceCodePrompt> StartDeviceCodeLoginAsync(string tenantHint)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            string tenantSegment = String.IsNullOrWhiteSpace(tenantHint) ? "organizations" : Uri.EscapeDataString(tenantHint.Trim());
            string url = String.Format("https://login.microsoftonline.com/{0}/oauth2/v2.0/devicecode", tenantSegment);
            string body = String.Format("client_id={0}&scope={1}",
                Uri.EscapeDataString(GraphPublicClientId),
                Uri.EscapeDataString(DefaultGraphScopes));

            int dummyStatus;
            string json = await Task.Run(() => HttpPostForm(url, body, out dummyStatus));
            var ser = new JavaScriptSerializer();
            var dict = ser.Deserialize<Dictionary<string, object>>(json);

            if (dict == null || !dict.ContainsKey("device_code"))
                throw new InvalidOperationException("Failed to initiate Entra ID Device Code flow: " + json);

            return new M365DeviceCodePrompt
            {
                DeviceCode = Convert.ToString(dict["device_code"]),
                UserCode = dict.ContainsKey("user_code") ? Convert.ToString(dict["user_code"]) : "",
                VerificationUri = dict.ContainsKey("verification_uri") ? Convert.ToString(dict["verification_uri"]) : "https://microsoft.com/devicelogin",
                ExpiresInSeconds = dict.ContainsKey("expires_in") ? Convert.ToInt32(dict["expires_in"]) : 900,
                IntervalSeconds = dict.ContainsKey("interval") ? Math.Max(3, Convert.ToInt32(dict["interval"])) : 5,
                Message = dict.ContainsKey("message") ? Convert.ToString(dict["message"]) : ""
            };
        }

        public static async Task<M365TenantSession> PollTokenAndLoadTenantAsync(
            M365DeviceCodePrompt prompt,
            string tenantHint,
            Action<string> onLog,
            CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            string tenantSegment = String.IsNullOrWhiteSpace(tenantHint) ? "organizations" : Uri.EscapeDataString(tenantHint.Trim());
            string tokenUrl = String.Format("https://login.microsoftonline.com/{0}/oauth2/v2.0/token", tenantSegment);
            string postBody = String.Format(
                "grant_type=urn:ietf:params:oauth:grant-type:device_code&client_id={0}&device_code={1}",
                Uri.EscapeDataString(GraphPublicClientId),
                Uri.EscapeDataString(prompt.DeviceCode));

            var ser = new JavaScriptSerializer();
            DateTime deadline = DateTime.UtcNow.AddSeconds(prompt.ExpiresInSeconds);
            string accessToken = null;

            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(prompt.IntervalSeconds * 1000, ct);

                int statusCode = 0;
                string respText = await Task.Run(() => HttpPostForm(tokenUrl, postBody, out statusCode), ct);
                var data = ser.Deserialize<Dictionary<string, object>>(respText);
                if (data != null && data.ContainsKey("access_token"))
                {
                    accessToken = Convert.ToString(data["access_token"]);
                    break;
                }

                if (data != null && data.ContainsKey("error"))
                {
                    string err = Convert.ToString(data["error"]);
                    if (err == "authorization_pending" || err == "slow_down")
                        continue;
                    string desc = data.ContainsKey("error_description") ? Convert.ToString(data["error_description"]) : err;
                    throw new InvalidOperationException("Entra ID authentication failed: " + desc);
                }
            }

            if (String.IsNullOrEmpty(accessToken))
                throw new TimeoutException("Device code sign-in timed out before completion.");

            if (onLog != null) onLog("[M365] Token acquired! Querying tenant organization, verified domains, and Teams Rooms licenses...");

            var session = new M365TenantSession { IsConnected = true, AccessToken = accessToken };
            await Task.Run(() => PopulateTenantMetadata(session, onLog), ct);
            return session;
        }

        private static void PopulateTenantMetadata(M365TenantSession session, Action<string> onLog)
        {
            var ser = new JavaScriptSerializer();

            try
            {
                string meJson = GraphRequest("GET", "https://graph.microsoft.com/v1.0/me?$select=userPrincipalName,displayName", session.AccessToken, null);
                var me = ser.Deserialize<Dictionary<string, object>>(meJson);
                if (me != null && me.ContainsKey("userPrincipalName"))
                    session.SignedInAdminUpn = Convert.ToString(me["userPrincipalName"]);
            }
            catch { }

            try
            {
                string orgJson = GraphRequest("GET", "https://graph.microsoft.com/v1.0/organization?$select=id,displayName,countryLetterCode", session.AccessToken, null);
                var orgRoot = ser.Deserialize<Dictionary<string, object>>(orgJson);
                if (orgRoot != null && orgRoot.ContainsKey("value"))
                {
                    var arr = orgRoot["value"] as ArrayList;
                    if (arr != null && arr.Count > 0)
                    {
                        var org = arr[0] as Dictionary<string, object>;
                        if (org != null)
                        {
                            session.TenantId = org.ContainsKey("id") ? Convert.ToString(org["id"]) : "";
                            session.OrganizationDisplayName = org.ContainsKey("displayName") ? Convert.ToString(org["displayName"]) : "";
                            string cc = org.ContainsKey("countryLetterCode") ? Convert.ToString(org["countryLetterCode"]) : "";
                            if (!String.IsNullOrWhiteSpace(cc))
                                session.DefaultCountryCode = cc.Trim().ToUpperInvariant();
                        }
                    }
                }
            }
            catch { }

            try
            {
                string domJson = GraphRequest("GET", "https://graph.microsoft.com/v1.0/domains", session.AccessToken, null);
                var domRoot = ser.Deserialize<Dictionary<string, object>>(domJson);
                if (domRoot != null && domRoot.ContainsKey("value"))
                {
                    var arr = domRoot["value"] as ArrayList;
                    if (arr != null)
                    {
                        foreach (object item in arr)
                        {
                            var d = item as Dictionary<string, object>;
                            if (d != null && d.ContainsKey("id"))
                            {
                                bool verified = !d.ContainsKey("isVerified") || Convert.ToBoolean(d["isVerified"]);
                                if (verified)
                                {
                                    bool isDefault = d.ContainsKey("isDefault") && Convert.ToBoolean(d["isDefault"]);
                                    string domId = Convert.ToString(d["id"]);
                                    if (isDefault) session.VerifiedDomains.Insert(0, domId);
                                    else session.VerifiedDomains.Add(domId);
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string skuJson = GraphRequest("GET", "https://graph.microsoft.com/v1.0/subscribedSkus", session.AccessToken, null);
                var skuRoot = ser.Deserialize<Dictionary<string, object>>(skuJson);
                if (skuRoot != null && skuRoot.ContainsKey("value"))
                {
                    var arr = skuRoot["value"] as ArrayList;
                    if (arr != null)
                    {
                        foreach (object item in arr)
                        {
                            var s = item as Dictionary<string, object>;
                            if (s == null) continue;
                            string skuId = s.ContainsKey("skuId") ? Convert.ToString(s["skuId"]) : "";
                            string part = s.ContainsKey("skuPartNumber") ? Convert.ToString(s["skuPartNumber"]) : "";
                            int consumed = s.ContainsKey("consumedUnits") ? Convert.ToInt32(s["consumedUnits"]) : 0;
                            int enabled = 0;
                            if (s.ContainsKey("prepaidUnits"))
                            {
                                var pu = s["prepaidUnits"] as Dictionary<string, object>;
                                if (pu != null && pu.ContainsKey("enabled"))
                                    enabled = Convert.ToInt32(pu["enabled"]);
                            }

                            bool isMtr;
                            string friendly = MapFriendlySkuName(part, out isMtr);
                            session.LicenseSkus.Add(new M365LicenseSku
                            {
                                SkuId = skuId,
                                SkuPartNumber = part,
                                FriendlyName = friendly,
                                EnabledUnits = enabled,
                                ConsumedUnits = consumed,
                                IsTeamsRoomsSku = isMtr
                            });
                        }
                    }
                }

                session.LicenseSkus = session.LicenseSkus
                    .OrderByDescending(x => x.IsTeamsRoomsSku)
                    .ThenByDescending(x => x.AvailableUnits)
                    .ToList();
            }
            catch { }

            if (onLog != null)
            {
                int mtrSkus = session.LicenseSkus.Count(x => x.IsTeamsRoomsSku);
                onLog(String.Format("[M365] Connected to '{0}' ({1}) as {2} | {3} domain(s) | {4} Teams Rooms SKU(s).",
                    session.OrganizationDisplayName, session.TenantId, session.SignedInAdminUpn, session.VerifiedDomains.Count, mtrSkus));
            }
        }

        private static string MapFriendlySkuName(string partNumber, out bool isMtr)
        {
            string p = (partNumber ?? "").ToUpperInvariant();
            if (p.Contains("TEAMS_ROOMS_PRO") || p == "MTR_PRO" || p.Contains("MICROSOFT_TEAMS_ROOMS_PRO"))
            {
                isMtr = true;
                return "Microsoft Teams Rooms Pro";
            }
            if (p.Contains("TEAMS_ROOMS_BASIC") || p.Contains("MICROSOFT_TEAMS_ROOMS_BASIC"))
            {
                isMtr = true;
                return "Microsoft Teams Rooms Basic (Free up to 25 rooms)";
            }
            if (p == "MEETING_ROOM" || p.Contains("TEAMS_ROOM") || p.Contains("ROOMS_STANDARD"))
            {
                isMtr = true;
                return "Microsoft Teams Rooms Standard / Meeting Room";
            }
            isMtr = false;
            return partNumber;
        }

        public static async Task<string> ProvisionRoomAccountViaGraphAsync(
            M365TenantSession session,
            string displayName,
            string alias,
            string domain,
            string password,
            string usageLocation,
            string licenseSkuId,
            Action<string> onLog)
        {
            if (session == null || !session.IsConnected || String.IsNullOrEmpty(session.AccessToken))
                throw new InvalidOperationException("Please connect to your Microsoft 365 tenant first.");

            string cleanAlias = alias.Trim();
            int atIdx = cleanAlias.IndexOf('@');
            if (atIdx > 0) cleanAlias = cleanAlias.Substring(0, atIdx);

            string upn = cleanAlias + "@" + domain.Trim();
            string loc = String.IsNullOrWhiteSpace(usageLocation) ? "US" : usageLocation.Trim().ToUpperInvariant();
            var ser = new JavaScriptSerializer();

            return await Task.Run(() =>
            {
                string userId = null;
                try
                {
                    string existingJson = GraphRequest("GET",
                        "https://graph.microsoft.com/v1.0/users/" + Uri.EscapeDataString(upn) + "?$select=id,userPrincipalName",
                        session.AccessToken, null);
                    var exObj = ser.Deserialize<Dictionary<string, object>>(existingJson);
                    if (exObj != null && exObj.ContainsKey("id"))
                    {
                        userId = Convert.ToString(exObj["id"]);
                        if (onLog != null) onLog("[GRAPH] Account " + upn + " exists (ObjectId: " + userId + "). Updating usageLocation & password policy...");
                        var patchBody = new Dictionary<string, object>
                        {
                            { "accountEnabled", true },
                            { "usageLocation", loc },
                            { "passwordPolicies", "DisablePasswordExpiration" },
                            { "passwordProfile", new Dictionary<string, object> {
                                { "forceChangePasswordNextSignIn", false },
                                { "password", password }
                            }}
                        };
                        GraphRequest("PATCH", "https://graph.microsoft.com/v1.0/users/" + Uri.EscapeDataString(userId),
                            session.AccessToken, ser.Serialize(patchBody));
                    }
                }
                catch { }

                if (String.IsNullOrEmpty(userId))
                {
                    if (onLog != null) onLog("[GRAPH] Creating Microsoft 365 Room Account: " + upn + " ...");
                    var createBody = new Dictionary<string, object>
                    {
                        { "accountEnabled", true },
                        { "displayName", String.IsNullOrWhiteSpace(displayName) ? cleanAlias : displayName.Trim() },
                        { "mailNickname", cleanAlias },
                        { "userPrincipalName", upn },
                        { "usageLocation", loc },
                        { "jobTitle", "Microsoft Teams Room Resource" },
                        { "passwordPolicies", "DisablePasswordExpiration" },
                        { "passwordProfile", new Dictionary<string, object> {
                            { "forceChangePasswordNextSignIn", false },
                            { "password", password }
                        }}
                    };

                    string createdJson = GraphRequest("POST", "https://graph.microsoft.com/v1.0/users",
                        session.AccessToken, ser.Serialize(createBody));
                    var crObj = ser.Deserialize<Dictionary<string, object>>(createdJson);
                    if (crObj != null && crObj.ContainsKey("id"))
                        userId = Convert.ToString(crObj["id"]);
                    if (onLog != null) onLog("[GRAPH] Created Entra ID Account " + upn + " (ObjectId: " + userId + ").");
                }

                if (!String.IsNullOrWhiteSpace(licenseSkuId) && !String.IsNullOrEmpty(userId))
                {
                    if (onLog != null) onLog("[GRAPH] Assigning Teams Rooms license SKU (" + licenseSkuId + ") to " + upn + " ...");
                    var licPayload = new Dictionary<string, object>
                    {
                        { "addLicenses", new object[] { new Dictionary<string, object> { { "skuId", licenseSkuId } } } },
                        { "removeLicenses", new object[] { } }
                    };
                    try
                    {
                        GraphRequest("POST", "https://graph.microsoft.com/v1.0/users/" + Uri.EscapeDataString(userId) + "/assignLicense",
                            session.AccessToken, ser.Serialize(licPayload));
                        if (onLog != null) onLog("[GRAPH] Teams Rooms license assigned successfully!");
                    }
                    catch (Exception lex)
                    {
                        if (onLog != null) onLog("[GRAPH] License note (may already be assigned): " + lex.Message);
                    }
                }

                return upn;
            });
        }

        public static async Task<string> SendTestTeamsMeetingToRoomAsync(
            M365TenantSession session,
            string roomUpn,
            string meetingSubject,
            Action<string> onLog)
        {
            if (session == null || !session.IsConnected || String.IsNullOrEmpty(session.AccessToken))
                throw new InvalidOperationException("Connect to Microsoft 365 in Stage 3 first to send a live Teams test meeting.");
            if (String.IsNullOrWhiteSpace(roomUpn))
                throw new ArgumentException("Enter the Room Resource Account email/UPN first.");

            var ser = new JavaScriptSerializer();
            return await Task.Run(() =>
            {
                DateTime startUtc = DateTime.UtcNow.AddMinutes(1);
                DateTime endUtc = startUtc.AddMinutes(45);
                string subj = String.IsNullOrWhiteSpace(meetingSubject)
                    ? "MTR USB Booted Room — Live Audio/Video Test Meeting"
                    : meetingSubject.Trim();

                var evBody = new Dictionary<string, object>
                {
                    { "subject", subj },
                    { "body", new Dictionary<string, object> {
                        { "contentType", "HTML" },
                        { "content", "<p>Live Microsoft Teams Rooms meeting scheduled from <b>TeamsRoomsUsbStudio</b>. Tap <b>Join</b> on your USB-booted Teams Room console!</p>" }
                    }},
                    { "start", new Dictionary<string, object> {
                        { "dateTime", startUtc.ToString("yyyy-MM-ddTHH:mm:ss") },
                        { "timeZone", "UTC" }
                    }},
                    { "end", new Dictionary<string, object> {
                        { "dateTime", endUtc.ToString("yyyy-MM-ddTHH:mm:ss") },
                        { "timeZone", "UTC" }
                    }},
                    { "location", new Dictionary<string, object> {
                        { "displayName", roomUpn.Trim() },
                        { "locationEmailAddress", roomUpn.Trim() }
                    }},
                    { "attendees", new object[] {
                        new Dictionary<string, object> {
                            { "emailAddress", new Dictionary<string, object> { { "address", roomUpn.Trim() }, { "name", roomUpn.Trim() } } },
                            { "type", "resource" }
                        }
                    }},
                    { "isOnlineMeeting", true },
                    { "onlineMeetingProvider", "teamsForBusiness" }
                };

                if (onLog != null) onLog("[MEETING] Scheduling live Teams meeting with room " + roomUpn + " ...");
                string resp = GraphRequest("POST", "https://graph.microsoft.com/v1.0/me/events", session.AccessToken, ser.Serialize(evBody));
                var parsed = ser.Deserialize<Dictionary<string, object>>(resp);
                string joinUrl = "";
                if (parsed != null && parsed.ContainsKey("onlineMeeting"))
                {
                    var om = parsed["onlineMeeting"] as Dictionary<string, object>;
                    if (om != null && om.ContainsKey("joinUrl"))
                        joinUrl = Convert.ToString(om["joinUrl"]);
                }

                if (onLog != null)
                    onLog("[MEETING] Sent! Join URL: " + joinUrl);
                return joinUrl;
            });
        }

        public static string GenerateExchangeAndTeamsOnboardingPs1(
            string displayName,
            string roomUpn,
            string password,
            string usageLocation,
            string skuPartNumber)
        {
            string safeUpn = (String.IsNullOrWhiteSpace(roomUpn) ? "mtr-usbroom-01@yourdomain.com" : roomUpn.Trim()).Replace("'", "''");
            string alias = safeUpn.Contains("@") ? safeUpn.Substring(0, safeUpn.IndexOf('@')) : safeUpn;
            string safeDisp = (String.IsNullOrWhiteSpace(displayName) ? "Teams Room USB 01" : displayName.Trim()).Replace("'", "''");
            string safePass = (String.IsNullOrEmpty(password) ? "P@ssw0rdMTR!2026" : password).Replace("'", "''");
            string safeLoc = (String.IsNullOrWhiteSpace(usageLocation) ? "US" : usageLocation.Trim().ToUpperInvariant()).Replace("'", "''");
            string safeSku = (String.IsNullOrWhiteSpace(skuPartNumber) ? "Microsoft_Teams_Rooms_Basic" : skuPartNumber.Trim()).Replace("'", "''");

            var sb = new StringBuilder();
            sb.AppendLine("# =============================================================================");
            sb.AppendLine("# Microsoft 365 Tenant Onboarding Script for USB-Provisioned Teams Room");
            sb.AppendLine("# Configures Exchange Online Room Mailbox + Calendar AutoAccept + MTR Policy");
            sb.AppendLine("# =============================================================================");
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine(String.Format("$RoomUpn = '{0}'", safeUpn));
            sb.AppendLine(String.Format("$RoomAlias = '{0}'", alias));
            sb.AppendLine(String.Format("$RoomDisplayName = '{0}'", safeDisp));
            sb.AppendLine(String.Format("$RoomPassword = '{0}'", safePass));
            sb.AppendLine(String.Format("$UsageLocation = '{0}'", safeLoc));
            sb.AppendLine(String.Format("$PreferredSkuPart = '{0}'", safeSku));
            sb.AppendLine();
            sb.AppendLine("Write-Host '1. Connecting to Exchange Online...' -ForegroundColor Cyan");
            sb.AppendLine("Import-Module ExchangeOnlineManagement");
            sb.AppendLine("Connect-ExchangeOnline -ShowBanner:$false");
            sb.AppendLine();
            sb.AppendLine("$secPass = ConvertTo-SecureString $RoomPassword -AsPlainText -Force");
            sb.AppendLine("$existingMbx = Get-Mailbox -Identity $RoomUpn -ErrorAction SilentlyContinue");
            sb.AppendLine("if (-not $existingMbx) {");
            sb.AppendLine("    Write-Host \"Creating new Exchange Room Resource Mailbox: $RoomUpn ...\" -ForegroundColor Green");
            sb.AppendLine("    New-Mailbox -MicrosoftOnlineServicesID $RoomUpn -Alias $RoomAlias -Name $RoomDisplayName -DisplayName $RoomDisplayName -Room -EnableRoomMailboxAccount $true -RoomMailboxPassword $secPass");
            sb.AppendLine("} else {");
            sb.AppendLine("    Write-Host \"Mailbox $RoomUpn exists. Ensuring Type = Room...\" -ForegroundColor Yellow");
            sb.AppendLine("    if ($existingMbx.RecipientTypeDetails -ne 'RoomMailbox') { Set-Mailbox -Identity $RoomUpn -Type Room }");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("Write-Host '2. Applying Microsoft Teams Rooms Calendar Processing Best Practices...' -ForegroundColor Cyan");
            sb.AppendLine("Set-CalendarProcessing -Identity $RoomUpn `");
            sb.AppendLine("    -AutomateProcessing AutoAccept `");
            sb.AppendLine("    -AddOrganizerToSubject $false `");
            sb.AppendLine("    -DeleteComments $false `");
            sb.AppendLine("    -DeleteSubject $false `");
            sb.AppendLine("    -ProcessExternalMeetingMessages $true `");
            sb.AppendLine("    -RemovePrivateProperty $false `");
            sb.AppendLine("    -AddAdditionalResponse $true `");
            sb.AppendLine("    -AdditionalResponse 'This Microsoft Teams Room automatically accepted your meeting!'");
            sb.AppendLine();
            sb.AppendLine("Write-Host '3. Room Mailbox ready! Ensure Interactive MFA is excluded for this Room Account.' -ForegroundColor Green");
            return sb.ToString();
        }

        private static string HttpPostForm(string url, string formBody, out int statusCode)
        {
            statusCode = 0;
            byte[] bytes = Encoding.UTF8.GetBytes(formBody);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            req.ContentLength = bytes.Length;
            req.Timeout = 25000;

            try
            {
                using (Stream s = req.GetRequestStream())
                    s.Write(bytes, 0, bytes.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    statusCode = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    statusCode = (int)errResp.StatusCode;
                    using (StreamReader sr = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                        return sr.ReadToEnd();
                }
                throw;
            }
        }

        private static string GraphRequest(string method, string url, string bearerToken, string jsonBody)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Headers["Authorization"] = "Bearer " + bearerToken;
            req.Accept = "application/json";
            req.Timeout = 30000;

            if (!String.IsNullOrEmpty(jsonBody))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream())
                    s.Write(bytes, 0, bytes.Length);
            }

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException wex)
            {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    using (StreamReader sr = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                    {
                        string detail = sr.ReadToEnd();
                        throw new InvalidOperationException(String.Format("Graph HTTP {0}: {1}", (int)errResp.StatusCode, detail));
                    }
                }
                throw;
            }
        }
    }
}
