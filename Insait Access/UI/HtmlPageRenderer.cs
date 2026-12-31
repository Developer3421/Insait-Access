using System.Globalization;
using System.Net;
using System.Text;

namespace Insait_Access;

/// <summary>
/// Renders the self-contained Insait Access web application at GET "/" directly in C#.
/// Uses the simplified Orange-Purple dark theme from Insait Web Workspace, native HTML <dialog>,
/// responsive @container table, :user-invalid validation, and WebUtility.HtmlEncode on all server values.
/// </summary>
public static class HtmlPageRenderer
{
    public static string RenderWebApp(
        IReadOnlyList<UserResponse> users,
        bool isCorrupted = false,
        string? corruptionReason = null)
    {
        var sb = new StringBuilder(32768);
        var encodedTotal = WebUtility.HtmlEncode(users.Count.ToString(CultureInfo.InvariantCulture));

        var adminCount = 0;
        var managerCount = 0;
        var memberCount = 0;
        var guestCount = 0;

        foreach (var u in users)
        {
            if (string.Equals(u.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)) adminCount++;
            else if (string.Equals(u.Role, UserRoles.Manager, StringComparison.OrdinalIgnoreCase)) managerCount++;
            else if (string.Equals(u.Role, UserRoles.Member, StringComparison.OrdinalIgnoreCase)) memberCount++;
            else if (string.Equals(u.Role, UserRoles.Guest, StringComparison.OrdinalIgnoreCase)) guestCount++;
        }

        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\">");
        sb.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine("  <title>Insait Access &mdash; Office &amp; Club Directory</title>");
        sb.AppendLine("  <style>");
        AppendStyles(sb);
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        // Top Bar (simplified Insait Web Workspace style)
        sb.AppendLine("  <header class=\"ws-topbar\">");
        sb.AppendLine("    <a href=\"/\" class=\"brand\">");
        sb.AppendLine("      <span class=\"brand-mark\" aria-hidden=\"true\">&#x1F6E1;&#xFE0F;</span>");
        sb.AppendLine("      Insait <span>Access</span>");
        sb.AppendLine("    </a>");
        sb.AppendLine("    <nav class=\"ws-topbar-nav\" aria-label=\"Quick links\">");
        sb.AppendLine("      <button type=\"button\" id=\"btn-open-checkin\" class=\"ws-topbar-btn\">&#x2705; Access Check</button>");
        sb.AppendLine("      <a href=\"/swagger\" class=\"ws-topbar-btn\">&#x1F4DC; Swagger</a>");
        sb.AppendLine("      <a href=\"/health\" class=\"ws-topbar-btn\">&#x1FA7A; Health JSON</a>");
        sb.AppendLine("    </nav>");
        sb.AppendLine("    <div class=\"ws-topbar-spacer\"></div>");
        sb.AppendLine("    <div class=\"ws-topbar-actions\">");
        sb.Append("      <span id=\"health-pill\" class=\"status-pill ").Append(isCorrupted ? "status-bad" : "status-ok").AppendLine("\">");
        sb.Append("        <span class=\"dot\" aria-hidden=\"true\"></span> ");
        sb.AppendLine(isCorrupted ? "Storage Error" : "System Healthy");
        sb.AppendLine("      </span>");
        sb.AppendLine("      <button type=\"button\" id=\"btn-open-apikey\" class=\"ws-topbar-btn key-btn\">");
        sb.AppendLine("        &#x1F511; <span id=\"apikey-label\">Unlock Admin</span>");
        sb.AppendLine("      </button>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </header>");

        // Simplified Insait Hero
        sb.AppendLine("  <section class=\"ws-hero\">");
        sb.AppendLine("    <h1>Insait Access <span class=\"ws-badge\">OFFICE &amp; CLUB</span></h1>");
        sb.AppendLine("    <p>Member directory, role registry, and instant pass verification running on a single Native AOT server.</p>");
        sb.AppendLine("  </section>");

        sb.AppendLine("  <main class=\"container\">");

        // Status / Toast Banner (polite ARIA live region)
        sb.AppendLine("    <div id=\"status-banner\" class=\"banner\" role=\"status\" aria-live=\"polite\" hidden></div>");

        if (isCorrupted)
        {
            sb.AppendLine("    <div class=\"banner banner-error\">");
            sb.Append("      <strong>Write-protection active:</strong> Data file <code>users.dat</code> is corrupted and will not be overwritten. ");
            if (!string.IsNullOrWhiteSpace(corruptionReason))
            {
                sb.Append(WebUtility.HtmlEncode(corruptionReason));
            }
            sb.AppendLine();
            sb.AppendLine("    </div>");
        }

        // Compact Stat Strip
        sb.AppendLine("    <section class=\"stats-grid\" aria-label=\"Membership summary\">");
        sb.Append("      <div class=\"stat-card\"><span class=\"stat-value\" id=\"stat-total\">").Append(encodedTotal).AppendLine("</span><span class=\"stat-label\">Total People</span></div>");
        sb.Append("      <div class=\"stat-card\"><span class=\"stat-value\" id=\"stat-admin\">").Append(adminCount.ToString(CultureInfo.InvariantCulture)).AppendLine("</span><span class=\"stat-label\">Admins</span></div>");
        sb.Append("      <div class=\"stat-card\"><span class=\"stat-value\" id=\"stat-manager\">").Append(managerCount.ToString(CultureInfo.InvariantCulture)).AppendLine("</span><span class=\"stat-label\">Managers</span></div>");
        sb.Append("      <div class=\"stat-card\"><span class=\"stat-value\" id=\"stat-member\">").Append((memberCount + guestCount).ToString(CultureInfo.InvariantCulture)).AppendLine("</span><span class=\"stat-label\">Members &amp; Guests</span></div>");
        sb.AppendLine("    </section>");

        // Main Directory Card
        sb.AppendLine("    <section class=\"card\">");
        sb.AppendLine("      <div class=\"card-header\">");
        sb.AppendLine("        <div>");
        sb.AppendLine("          <h2 id=\"directory-heading\">Member Directory</h2>");
        sb.AppendLine("          <p id=\"mode-subtitle\" class=\"subtitle\">Read-only view &bull; Enter X-API-Key to create, edit, or remove members.</p>");
        sb.AppendLine("        </div>");
        sb.AppendLine("        <div class=\"header-buttons\">");
        sb.AppendLine("          <button type=\"button\" id=\"btn-verify-hero\" class=\"btn btn-secondary btn-sm\">&#x2705; Verify Pass</button>");
        sb.AppendLine("          <button type=\"button\" id=\"btn-add-user\" class=\"btn btn-primary btn-sm\" hidden>+ Add Member</button>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </div>");

        // Search & Role Filter (<search> landmark)
        sb.AppendLine("      <search class=\"toolbar\" aria-label=\"Filter members\">");
        sb.AppendLine("        <div class=\"search-box\">");
        sb.AppendLine("          <label for=\"filter-query\" class=\"visually-hidden\">Search by name, ID, or email</label>");
        sb.AppendLine("          <input type=\"search\" id=\"filter-query\" name=\"q\" placeholder=\"Search by name, ID, or email...\" autocomplete=\"off\" autocorrect=\"off\" autocapitalize=\"none\" spellcheck=\"false\">");
        sb.AppendLine("        </div>");
        sb.AppendLine("        <div class=\"role-filter\">");
        sb.AppendLine("          <label for=\"filter-role\" class=\"visually-hidden\">Filter by role</label>");
        sb.AppendLine("          <select id=\"filter-role\" name=\"role\">");
        sb.AppendLine("            <option value=\"\">All roles</option>");
        sb.AppendLine("            <option value=\"Admin\">Admin</option>");
        sb.AppendLine("            <option value=\"Manager\">Manager</option>");
        sb.AppendLine("            <option value=\"Member\">Member</option>");
        sb.AppendLine("            <option value=\"Guest\">Guest</option>");
        sb.AppendLine("          </select>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </search>");

        // Responsive Accessible Data Table
        sb.AppendLine("      <div tabindex=\"0\" role=\"region\" aria-labelledby=\"directory-heading\" class=\"table-wrapper\">");
        sb.AppendLine("        <table id=\"users-table\">");
        sb.AppendLine("          <caption class=\"visually-hidden\">Registered office and club members</caption>");
        sb.AppendLine("          <thead>");
        sb.AppendLine("            <tr>");
        sb.AppendLine("              <th scope=\"col\">ID</th>");
        sb.AppendLine("              <th scope=\"col\">Name</th>");
        sb.AppendLine("              <th scope=\"col\" class=\"admin-col\" hidden>Email</th>");
        sb.AppendLine("              <th scope=\"col\">Role</th>");
        sb.AppendLine("              <th scope=\"col\" class=\"admin-col actions-col\" hidden>Actions</th>");
        sb.AppendLine("            </tr>");
        sb.AppendLine("          </thead>");
        sb.AppendLine("          <tbody id=\"users-tbody\">");

        if (users.Count == 0)
        {
            sb.AppendLine("            <tr id=\"empty-row\">");
            sb.AppendLine("              <td colspan=\"5\" class=\"empty-cell\">No members registered yet. Unlock Admin with your API Key to add the first member.</td>");
            sb.AppendLine("            </tr>");
        }
        else
        {
            foreach (var user in users)
            {
                var encodedId = WebUtility.HtmlEncode(user.Id.ToString(CultureInfo.InvariantCulture));
                var encodedName = WebUtility.HtmlEncode(user.Name);
                var encodedRole = WebUtility.HtmlEncode(user.Role);
                var roleClass = GetRoleCssSlug(user.Role);

                sb.Append("            <tr data-id=\"").Append(encodedId)
                  .Append("\" data-name=\"").Append(encodedName)
                  .Append("\" data-role=\"").Append(encodedRole).AppendLine("\">");
                sb.Append("              <td class=\"id-cell\">#").Append(encodedId).AppendLine("</td>");
                sb.Append("              <th scope=\"row\">").Append(encodedName).AppendLine("</th>");
                sb.AppendLine("              <td class=\"admin-col\" hidden>&mdash;</td>");
                sb.Append("              <td><span class=\"role-badge role-").Append(roleClass).Append("\">").Append(encodedRole).AppendLine("</span></td>");
                sb.AppendLine("              <td class=\"admin-col actions-col\" hidden></td>");
                sb.AppendLine("            </tr>");
            }
        }

        sb.AppendLine("          </tbody>");
        sb.AppendLine("        </table>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </section>");
        sb.AppendLine("  </main>");

        // Footer
        sb.AppendLine("  <footer class=\"ws-footer\">");
        sb.AppendLine("    <p>&copy; 2026 InsaitApps &nbsp;|&nbsp; Insait Access v1.0.1 (ASP.NET Core Native AOT) &nbsp;|&nbsp; <a href=\"/health\">Health</a> &bull; <a href=\"/swagger\">Swagger UI</a></p>");
        sb.AppendLine("  </footer>");

        // Dialog 1: API Key Unlock / Lock
        AppendApiKeyDialog(sb);

        // Dialog 2: Create / Edit Member
        AppendUserFormDialog(sb);

        // Dialog 3: Delete Confirmation
        AppendDeleteDialog(sb);

        // Dialog 4: Access Check / Pass Verification (POST /login)
        AppendCheckInDialog(sb);

        // Polite screen-reader announcer for form validation
        sb.AppendLine("  <div id=\"sr-announcer\" class=\"visually-hidden\" aria-live=\"polite\"></div>");

        sb.AppendLine("  <script>");
        AppendClientScript(sb);
        sb.AppendLine("  </script>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");

        return sb.ToString();
    }

    private static string GetRoleCssSlug(string role) => role.ToLowerInvariant() switch
    {
        "admin" => "admin",
        "manager" => "manager",
        "guest" => "guest",
        _ => "member"
    };

    private static void AppendApiKeyDialog(StringBuilder sb)
    {
        sb.AppendLine("  <dialog id=\"apikey-dialog\" closedby=\"any\" aria-labelledby=\"apikey-dialog-title\">");
        sb.AppendLine("    <div class=\"dialog-box\">");
        sb.AppendLine("      <div class=\"dialog-header\">");
        sb.AppendLine("        <h1 id=\"apikey-dialog-title\">Admin API Key</h1>");
        sb.AppendLine("        <button type=\"button\" class=\"icon-close\" data-close-dialog=\"apikey-dialog\" aria-label=\"Close dialog\">&times;</button>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <p class=\"dialog-desc\">Paste the <code>X-API-Key</code> printed in the server console (or set via <code>API_KEY</code>) to unlock member creation, editing, and deletion.</p>");
        sb.AppendLine("      <form id=\"apikey-form\" method=\"post\" action=\"/users\" novalidate>");
        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"apikey-input\">X-API-Key <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <span id=\"apikey-hint\" class=\"hint\">Stored only in this browser tab (sessionStorage).</span>");
        sb.AppendLine("          <div class=\"secret-row\">");
        sb.AppendLine("            <input type=\"password\" id=\"apikey-input\" name=\"apiKey\" required autocomplete=\"off\" autocorrect=\"off\" autocapitalize=\"none\" spellcheck=\"false\" aria-describedby=\"apikey-hint\" data-error=\"apikey-error\" autofocus>");
        sb.AppendLine("            <button type=\"button\" class=\"btn-eye\" data-toggle-secret=\"apikey-input\" aria-pressed=\"false\" aria-label=\"Show API key\">Show</button>");
        sb.AppendLine("          </div>");
        sb.AppendLine("          <div id=\"apikey-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Please enter a valid API key.</div>");
        sb.AppendLine("        </div>");
        sb.AppendLine("        <div id=\"apikey-server-error\" class=\"inline-alert\" role=\"alert\" hidden></div>");
        sb.AppendLine("        <div class=\"dialog-actions\">");
        sb.AppendLine("          <button type=\"button\" id=\"btn-clear-apikey\" class=\"btn btn-danger-ghost\" hidden>Lock Admin</button>");
        sb.AppendLine("          <button type=\"button\" class=\"btn btn-ghost\" data-close-dialog=\"apikey-dialog\">Cancel</button>");
        sb.AppendLine("          <button type=\"submit\" id=\"btn-save-apikey\" class=\"btn btn-primary\">Verify &amp; Unlock</button>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </form>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </dialog>");
    }

    private static void AppendUserFormDialog(StringBuilder sb)
    {
        sb.AppendLine("  <dialog id=\"user-dialog\" closedby=\"closerequest\" aria-labelledby=\"user-dialog-title\">");
        sb.AppendLine("    <div class=\"dialog-box\">");
        sb.AppendLine("      <div class=\"dialog-header\">");
        sb.AppendLine("        <h1 id=\"user-dialog-title\">Add Member</h1>");
        sb.AppendLine("        <button type=\"button\" class=\"icon-close\" data-close-dialog=\"user-dialog\" aria-label=\"Close dialog\">&times;</button>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <form id=\"user-form\" method=\"post\" action=\"/users\">");
        sb.AppendLine("        <input type=\"hidden\" id=\"user-id\" name=\"id\" value=\"\">");

        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"user-name\">Full Name <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <span id=\"user-name-hint\" class=\"hint\">2 to 100 characters.</span>");
        sb.AppendLine("          <input type=\"text\" id=\"user-name\" name=\"name\" required minlength=\"2\" maxlength=\"100\" autocomplete=\"name\" aria-describedby=\"user-name-hint\" data-error=\"user-name-error\" autofocus>");
        sb.AppendLine("          <div id=\"user-name-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Enter a name between 2 and 100 characters.</div>");
        sb.AppendLine("        </div>");

        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"user-email\">Email Address <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <span id=\"user-email-hint\" class=\"hint\">Must be unique (e.g. member@office.org).</span>");
        sb.AppendLine("          <input type=\"email\" id=\"user-email\" name=\"email\" required maxlength=\"254\" autocomplete=\"email\" autocorrect=\"off\" autocapitalize=\"none\" spellcheck=\"false\" aria-describedby=\"user-email-hint\" data-error=\"user-email-error\">");
        sb.AppendLine("          <div id=\"user-email-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Enter a valid email address in the format name@domain.com.</div>");
        sb.AppendLine("        </div>");

        sb.AppendLine("        <fieldset class=\"role-fieldset\">");
        sb.AppendLine("          <legend>Access Role <span aria-hidden=\"true\">*</span></legend>");
        sb.AppendLine("          <div class=\"role-options\">");
        sb.AppendLine("            <div class=\"role-choice\"><input type=\"radio\" id=\"role-admin\" name=\"role\" value=\"Admin\" required><label for=\"role-admin\">Admin</label></div>");
        sb.AppendLine("            <div class=\"role-choice\"><input type=\"radio\" id=\"role-manager\" name=\"role\" value=\"Manager\"><label for=\"role-manager\">Manager</label></div>");
        sb.AppendLine("            <div class=\"role-choice\"><input type=\"radio\" id=\"role-member\" name=\"role\" value=\"Member\" checked><label for=\"role-member\">Member</label></div>");
        sb.AppendLine("            <div class=\"role-choice\"><input type=\"radio\" id=\"role-guest\" name=\"role\" value=\"Guest\"><label for=\"role-guest\">Guest</label></div>");
        sb.AppendLine("          </div>");
        sb.AppendLine("        </fieldset>");

        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"user-password\" id=\"user-password-label\">Access Password <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <span id=\"user-password-hint\" class=\"hint\">Minimum 8 characters (hashed with PBKDF2-SHA256, 600,000 iterations).</span>");
        sb.AppendLine("          <div class=\"secret-row\">");
        sb.AppendLine("            <input type=\"password\" id=\"user-password\" name=\"password\" required minlength=\"8\" maxlength=\"128\" autocomplete=\"new-password\" aria-describedby=\"user-password-hint\" data-error=\"user-password-error\">");
        sb.AppendLine("            <button type=\"button\" class=\"btn-eye\" data-toggle-secret=\"user-password\" aria-pressed=\"false\" aria-label=\"Show password\">Show</button>");
        sb.AppendLine("          </div>");
        sb.AppendLine("          <div id=\"user-password-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Password must be between 8 and 128 characters.</div>");
        sb.AppendLine("        </div>");

        sb.AppendLine("        <div id=\"user-server-error\" class=\"inline-alert\" role=\"alert\" hidden></div>");
        sb.AppendLine("        <div class=\"dialog-actions\">");
        sb.AppendLine("          <button type=\"button\" class=\"btn btn-ghost\" data-close-dialog=\"user-dialog\">Cancel</button>");
        sb.AppendLine("          <button type=\"submit\" id=\"btn-submit-user\" class=\"btn btn-primary\">Save Member</button>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </form>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </dialog>");
    }

    private static void AppendDeleteDialog(StringBuilder sb)
    {
        sb.AppendLine("  <dialog id=\"delete-dialog\" closedby=\"any\" aria-labelledby=\"delete-dialog-title\">");
        sb.AppendLine("    <div class=\"dialog-box\">");
        sb.AppendLine("      <div class=\"dialog-header\">");
        sb.AppendLine("        <h1 id=\"delete-dialog-title\">Remove Member?</h1>");
        sb.AppendLine("        <button type=\"button\" class=\"icon-close\" data-close-dialog=\"delete-dialog\" aria-label=\"Close dialog\">&times;</button>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <p class=\"dialog-desc\">Are you sure you want to revoke access and delete <strong id=\"delete-target-name\"></strong>? This action updates <code>users.dat</code> immediately.</p>");
        sb.AppendLine("      <div id=\"delete-server-error\" class=\"inline-alert\" role=\"alert\" hidden></div>");
        sb.AppendLine("      <div class=\"dialog-actions\">");
        sb.AppendLine("        <button type=\"button\" class=\"btn btn-ghost\" data-close-dialog=\"delete-dialog\" autofocus>Cancel</button>");
        sb.AppendLine("        <button type=\"button\" id=\"btn-confirm-delete\" class=\"btn btn-danger\">Delete Member</button>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </dialog>");
    }

    private static void AppendCheckInDialog(StringBuilder sb)
    {
        sb.AppendLine("  <dialog id=\"checkin-dialog\" closedby=\"any\" aria-labelledby=\"checkin-dialog-title\">");
        sb.AppendLine("    <div class=\"dialog-box\">");
        sb.AppendLine("      <div class=\"dialog-header\">");
        sb.AppendLine("        <h1 id=\"checkin-dialog-title\">Access Pass Verification</h1>");
        sb.AppendLine("        <button type=\"button\" class=\"icon-close\" data-close-dialog=\"checkin-dialog\" aria-label=\"Close dialog\">&times;</button>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <p class=\"dialog-desc\">Verify an office or club member's credentials via <code>POST /login</code> (rate-limited to protect against brute force).</p>");
        sb.AppendLine("      <form id=\"checkin-form\" method=\"post\" action=\"/login\">");
        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"checkin-email\">Member Email <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <input type=\"email\" id=\"checkin-email\" name=\"email\" required maxlength=\"254\" autocomplete=\"username\" autocorrect=\"off\" autocapitalize=\"none\" spellcheck=\"false\" data-error=\"checkin-email-error\" autofocus>");
        sb.AppendLine("          <div id=\"checkin-email-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Enter a valid member email address.</div>");
        sb.AppendLine("        </div>");

        sb.AppendLine("        <div class=\"field\">");
        sb.AppendLine("          <label for=\"checkin-password\">Password <span aria-hidden=\"true\">*</span></label>");
        sb.AppendLine("          <div class=\"secret-row\">");
        sb.AppendLine("            <input type=\"password\" id=\"checkin-password\" name=\"password\" required maxlength=\"128\" autocomplete=\"current-password\" data-error=\"checkin-password-error\">");
        sb.AppendLine("            <button type=\"button\" class=\"btn-eye\" data-toggle-secret=\"checkin-password\" aria-pressed=\"false\" aria-label=\"Show password\">Show</button>");
        sb.AppendLine("          </div>");
        sb.AppendLine("          <div id=\"checkin-password-error\" class=\"error-msg\"><span role=\"img\" aria-label=\"Error\">&#x26A0;&#xFE0F;</span> Enter the member's password.</div>");
        sb.AppendLine("        </div>");

        sb.AppendLine("        <div id=\"checkin-result\" class=\"checkin-result\" role=\"status\" aria-live=\"polite\" hidden></div>");
        sb.AppendLine("        <div class=\"dialog-actions\">");
        sb.AppendLine("          <button type=\"button\" class=\"btn btn-ghost\" data-close-dialog=\"checkin-dialog\">Close</button>");
        sb.AppendLine("          <button type=\"submit\" id=\"btn-submit-checkin\" class=\"btn btn-primary\">Verify Access</button>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </form>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </dialog>");
    }

    private static void AppendStyles(StringBuilder sb)
    {
        sb.AppendLine("""
            *, *::before, *::after { box-sizing: border-box; margin: 0; padding: 0; }

            :root {
              --orange: #ff6b00;
              --orange-light: #ff8c00;
              --orange-dark: #cc5500;
              --purple: #6a0dad;
              --purple-light: #9b30d0;
              --purple-dark: #450a7d;
              --bg-dark: #1a0a2e;
              --bg-card: #2a1050;
              --bg-input: #150726;
              --text-light: #f0e6ff;
              --text-muted: #c4a8e8;
              --border: rgba(255, 107, 0, 0.3);
              --border-strong: rgba(255, 140, 0, 0.6);
              --shadow: 0 4px 24px rgba(106, 13, 173, 0.4);
              --ok: #22c55e;
              --danger: #ef4444;
              --danger-bg: rgba(239, 68, 68, 0.16);
              color-scheme: dark;
            }

            body {
              font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif;
              background: var(--bg-dark);
              color: var(--text-light);
              min-height: 100dvh;
              display: flex;
              flex-direction: column;
              line-height: 1.55;
            }

            .visually-hidden:where(:not(:focus-within, :active)) {
              position: absolute !important;
              clip-path: inset(50%) !important;
              overflow: hidden !important;
              width: 1px !important;
              height: 1px !important;
              margin: -1px !important;
              padding: 0 !important;
              border: 0 !important;
              white-space: nowrap !important;
            }

            /* Topbar */
            .ws-topbar {
              background: linear-gradient(90deg, var(--purple-dark) 0%, var(--purple) 50%, var(--orange-dark) 100%);
              padding: 0.45rem 1.25rem;
              display: flex;
              align-items: center;
              flex-wrap: wrap;
              gap: 0.6rem;
              min-height: 52px;
              box-shadow: 0 2px 12px rgba(0, 0, 0, 0.45);
            }

            .brand {
              font-size: 1.1rem;
              font-weight: 700;
              color: #fff;
              text-decoration: none;
              display: inline-flex;
              align-items: center;
              gap: 0.4rem;
            }
            .brand span { color: var(--orange-light); }
            .brand-mark { font-size: 1.2rem; }

            .ws-topbar-nav, .ws-topbar-actions {
              display: flex;
              align-items: center;
              gap: 0.4rem;
              flex-wrap: wrap;
            }
            .ws-topbar-spacer { flex: 1; }

            .ws-topbar-btn {
              font: inherit;
              background: rgba(255, 255, 255, 0.1);
              border: 1px solid rgba(255, 255, 255, 0.18);
              border-radius: 7px;
              color: var(--text-light);
              padding: 0.35rem 0.75rem;
              font-size: 0.82rem;
              font-weight: 600;
              text-decoration: none;
              cursor: pointer;
              transition: background 0.15s, border-color 0.15s;
            }
            .ws-topbar-btn:hover {
              background: rgba(255, 107, 0, 0.28);
              border-color: var(--orange-light);
              color: #fff;
            }
            .key-btn.unlocked {
              background: rgba(34, 197, 94, 0.2);
              border-color: rgba(34, 197, 94, 0.6);
              color: #bbf7d0;
            }

            .status-pill {
              display: inline-flex;
              align-items: center;
              gap: 0.38rem;
              font-size: 0.78rem;
              font-weight: 600;
              padding: 0.28rem 0.65rem;
              border-radius: 999px;
              background: rgba(0, 0, 0, 0.28);
              border: 1px solid rgba(255, 255, 255, 0.16);
            }
            .status-pill .dot {
              width: 8px;
              height: 8px;
              border-radius: 50%;
              background: var(--ok);
            }
            .status-pill.status-bad .dot { background: var(--danger); }

            /* Simplified Hero */
            .ws-hero {
              background: linear-gradient(135deg, var(--purple-dark) 0%, var(--bg-dark) 62%, var(--orange-dark) 100%);
              text-align: center;
              padding: 2.1rem 1.25rem 1.7rem;
              border-bottom: 1px solid var(--border);
            }
            .ws-hero h1 {
              font-size: clamp(1.5rem, 3.5vw, 2.25rem);
              font-weight: 800;
              background: linear-gradient(90deg, var(--orange-light), #d896ff);
              -webkit-background-clip: text;
              -webkit-text-fill-color: transparent;
              background-clip: text;
              margin-bottom: 0.35rem;
            }
            .ws-badge {
              display: inline-block;
              font-size: 0.62rem;
              font-weight: 700;
              letter-spacing: 1.2px;
              padding: 0.18rem 0.55rem;
              border-radius: 5px;
              background: var(--orange);
              color: #fff;
              vertical-align: middle;
              -webkit-text-fill-color: #fff;
              margin-inline-start: 0.35rem;
            }
            .ws-hero p {
              color: var(--text-muted);
              font-size: 0.94rem;
              max-width: 600px;
              margin: 0 auto;
            }

            /* Main container */
            .container {
              width: 100%;
              max-width: 980px;
              margin: 1.6rem auto;
              padding: 0 1.25rem 2.5rem;
              flex: 1;
            }

            /* Stat cards */
            .stats-grid {
              display: grid;
              grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
              gap: 0.9rem;
              margin-bottom: 1.35rem;
            }
            .stat-card {
              background: var(--bg-card);
              border: 1px solid var(--border);
              border-radius: 12px;
              padding: 0.95rem 1.1rem;
              box-shadow: var(--shadow);
              display: flex;
              flex-direction: column;
            }
            .stat-value {
              font-size: 1.55rem;
              font-weight: 800;
              color: var(--orange-light);
              line-height: 1.15;
            }
            .stat-label {
              font-size: 0.8rem;
              color: var(--text-muted);
              margin-top: 0.15rem;
            }

            /* Card */
            .card {
              background: var(--bg-card);
              border: 1px solid var(--border);
              border-radius: 14px;
              padding: 1.5rem;
              box-shadow: var(--shadow);
            }
            .card-header {
              display: flex;
              justify-content: space-between;
              align-items: flex-start;
              flex-wrap: wrap;
              gap: 1rem;
              border-bottom: 1px solid var(--border);
              padding-bottom: 1rem;
              margin-bottom: 1.1rem;
            }
            .card-header h2 {
              font-size: 1.35rem;
              color: var(--orange-light);
            }
            .subtitle {
              font-size: 0.85rem;
              color: var(--text-muted);
              margin-top: 0.15rem;
            }
            .header-buttons {
              display: flex;
              gap: 0.55rem;
              flex-wrap: wrap;
            }

            /* Buttons */
            .btn {
              font: inherit;
              display: inline-flex;
              align-items: center;
              justify-content: center;
              gap: 0.35rem;
              padding: 0.62rem 1.25rem;
              min-height: 44px;
              border-radius: 8px;
              font-size: 0.92rem;
              font-weight: 600;
              cursor: pointer;
              border: 1px solid transparent;
              text-decoration: none;
              transition: filter 0.18s, transform 0.1s;
            }
            .btn:hover { filter: brightness(1.12); }
            .btn:active { transform: translateY(1px); }
            .btn:disabled { opacity: 0.55; cursor: not-allowed; }
            .btn-sm { padding: 0.45rem 0.95rem; min-height: 40px; font-size: 0.85rem; }
            .btn-xs { padding: 0.3rem 0.68rem; min-height: 34px; font-size: 0.78rem; border-radius: 6px; }
            .btn-primary {
              background: linear-gradient(90deg, var(--orange), var(--orange-dark));
              color: #fff;
            }
            .btn-secondary {
              background: linear-gradient(90deg, var(--purple), var(--purple-dark));
              border-color: rgba(255, 255, 255, 0.16);
              color: #fff;
            }
            .btn-ghost {
              background: rgba(255, 255, 255, 0.08);
              border-color: rgba(255, 255, 255, 0.18);
              color: var(--text-light);
            }
            .btn-danger {
              background: #dc2626;
              color: #fff;
            }
            .btn-danger-ghost {
              background: var(--danger-bg);
              border-color: rgba(239, 68, 68, 0.45);
              color: #fca5a5;
              margin-inline-end: auto;
            }

            /* Banners */
            .banner {
              padding: 0.8rem 1.1rem;
              border-radius: 10px;
              margin-bottom: 1.1rem;
              font-size: 0.9rem;
              border: 1px solid var(--border-strong);
              background: rgba(255, 107, 0, 0.14);
            }
            .banner-ok {
              background: rgba(34, 197, 94, 0.15);
              border-color: rgba(34, 197, 94, 0.5);
              color: #dcfce7;
            }
            .banner-error {
              background: var(--danger-bg);
              border-color: rgba(239, 68, 68, 0.55);
              color: #fee2e2;
            }

            /* Filter Toolbar */
            .toolbar {
              display: flex;
              gap: 0.75rem;
              flex-wrap: wrap;
              margin-bottom: 1rem;
            }
            .search-box { flex: 1 1 240px; }
            .role-filter { flex: 0 0 165px; }

            input, select {
              font: inherit;
              font-size: max(1rem, 0.95rem);
              width: 100%;
              min-height: 44px;
              padding: 0.55rem 0.8rem;
              border-radius: 8px;
              border: 1px solid rgba(196, 168, 232, 0.35);
              background: var(--bg-input);
              color: var(--text-light);
            }
            input:focus-visible, select:focus-visible, button:focus-visible, a:focus-visible, .table-wrapper:focus-visible {
              outline: 3px solid var(--orange-light);
              outline-offset: 2px;
            }

            /* Responsive Table with @container */
            .table-wrapper {
              overflow: auto;
              max-inline-size: 100%;
              container-type: inline-size;
              border-radius: 10px;
              border: 1px solid rgba(255, 107, 0, 0.22);
            }
            table {
              width: 100%;
              border-collapse: separate;
              border-spacing: 0;
              --label-id: "ID";
              --label-email: "Email";
              --label-role: "Role";
              --label-actions: "Actions";
            }
            thead {
              position: sticky;
              inset-block-start: 0;
              z-index: 1;
            }
            th, td {
              text-align: left;
              padding: 0.75rem 0.95rem;
              border-bottom: 1px solid rgba(255, 107, 0, 0.16);
              vertical-align: middle;
            }
            thead th {
              background: #361566;
              color: var(--orange-light);
              font-size: 0.83rem;
              text-transform: uppercase;
              letter-spacing: 0.6px;
            }
            tbody tr:hover { background: rgba(255, 107, 0, 0.07); }
            tbody th { font-weight: 600; color: #fff; }
            .id-cell { color: var(--text-muted); font-variant-numeric: tabular-nums; width: 70px; }
            .actions-col { text-align: right; white-space: nowrap; }
            .row-actions { display: inline-flex; gap: 0.4rem; }
            .empty-cell {
              text-align: center;
              padding: 2rem 1rem;
              color: var(--text-muted);
            }

            @container (width < 580px) {
              table, thead, tbody, tr, th, td { display: block; }
              thead { display: none; }
              tbody tr {
                padding: 0.75rem;
                border-bottom: 1px solid var(--border);
              }
              tbody th, tbody td {
                border-bottom: none;
                padding: 0.3rem 0.4rem;
              }
              tbody th {
                font-size: 1.05rem;
                color: var(--orange-light);
              }
              td.id-cell { width: auto; }
              td.id-cell::before { content: var(--label-id) ": "; color: var(--text-muted); font-weight: 600; }
              td:nth-child(3)::before { content: var(--label-email) ": "; color: var(--text-muted); font-weight: 600; }
              td:nth-child(4)::before { content: var(--label-role) ": "; color: var(--text-muted); font-weight: 600; }
              .actions-col { text-align: left; margin-top: 0.35rem; }
            }

            /* Role Badges */
            .role-badge {
              display: inline-block;
              padding: 0.18rem 0.62rem;
              border-radius: 999px;
              font-size: 0.78rem;
              font-weight: 700;
              border: 1px solid transparent;
            }
            .role-admin { background: rgba(255, 107, 0, 0.22); color: #ffb366; border-color: rgba(255, 107, 0, 0.5); }
            .role-manager { background: rgba(155, 48, 208, 0.28); color: #e9d5ff; border-color: rgba(155, 48, 208, 0.6); }
            .role-member { background: rgba(59, 130, 246, 0.2); color: #bfdbfe; border-color: rgba(59, 130, 246, 0.45); }
            .role-guest { background: rgba(148, 163, 184, 0.18); color: #cbd5e1; border-color: rgba(148, 163, 184, 0.4); }

            /* Footer */
            .ws-footer {
              text-align: center;
              padding: 1rem 1.25rem;
              color: var(--text-muted);
              font-size: 0.82rem;
              border-top: 1px solid var(--border);
              background: var(--purple-dark);
            }
            .ws-footer a { color: var(--orange-light); text-decoration: none; }
            .ws-footer a:hover { text-decoration: underline; }

            /* Native Modal Dialogs */
            dialog {
              margin: auto;
              padding: 0;
              border: 1px solid var(--border-strong);
              border-radius: 14px;
              background: var(--bg-card);
              color: var(--text-light);
              width: min(92vw, 480px);
              box-shadow: 0 18px 50px rgba(0, 0, 0, 0.72);
            }
            dialog:modal {
              overscroll-behavior: contain;
            }
            dialog::backdrop {
              background: rgba(10, 4, 20, 0.72);
              backdrop-filter: blur(3px);
              overflow: hidden;
              overscroll-behavior: contain;
            }
            .dialog-box { padding: 1.4rem 1.5rem; }
            .dialog-header {
              display: flex;
              justify-content: space-between;
              align-items: center;
              gap: 0.75rem;
              border-bottom: 1px solid var(--border);
              padding-bottom: 0.75rem;
              margin-bottom: 1rem;
            }
            .dialog-header h1 {
              font-size: 1.25rem;
              color: var(--orange-light);
            }
            .icon-close {
              background: transparent;
              border: 1px solid rgba(255, 255, 255, 0.16);
              color: var(--text-light);
              width: 36px;
              height: 36px;
              border-radius: 8px;
              font-size: 1.3rem;
              line-height: 1;
              cursor: pointer;
            }
            .icon-close:hover { background: rgba(255, 107, 0, 0.25); }
            .dialog-desc {
              font-size: 0.88rem;
              color: var(--text-muted);
              margin-bottom: 1rem;
            }

            /* Form Fields & Validation After Interaction */
            .field {
              display: flex;
              flex-direction: column;
              gap: 0.28rem;
              margin-block-end: 1.05rem;
            }
            .field label, .role-fieldset legend {
              font-size: 0.88rem;
              font-weight: 600;
              color: var(--text-light);
            }
            .hint {
              font-size: 0.78rem;
              color: var(--text-muted);
            }
            .secret-row {
              display: flex;
              gap: 0.45rem;
            }
            .secret-row input { flex: 1; }
            .btn-eye {
              font: inherit;
              font-size: 0.8rem;
              font-weight: 600;
              padding: 0 0.85rem;
              min-height: 44px;
              border-radius: 8px;
              border: 1px solid rgba(196, 168, 232, 0.35);
              background: rgba(255, 255, 255, 0.08);
              color: var(--text-light);
              cursor: pointer;
            }
            .btn-eye:hover { background: rgba(255, 107, 0, 0.22); }

            .error-msg {
              display: none;
              color: #fca5a5;
              font-size: 0.82rem;
              margin-top: 0.15rem;
            }
            input:is(:user-invalid, .user-invalid-fallback) {
              border-color: var(--danger);
              background: rgba(239, 68, 68, 0.1);
            }
            .field:has(input:is(:user-invalid, .user-invalid-fallback)) .error-msg {
              display: block;
            }
            input:is(:user-valid, .user-valid-fallback) {
              border-color: rgba(34, 197, 94, 0.65);
            }

            /* Radio Role Pills (4 exclusive choices) */
            .role-fieldset {
              border: none;
              margin-block-end: 1.05rem;
            }
            .role-options {
              display: grid;
              grid-template-columns: repeat(2, 1fr);
              gap: 0.5rem;
              margin-top: 0.4rem;
            }
            .role-choice {
              display: flex;
              align-items: center;
              gap: 0.5rem;
              background: var(--bg-input);
              border: 1px solid rgba(196, 168, 232, 0.3);
              border-radius: 8px;
              padding: 0.5rem 0.75rem;
            }
            .role-choice input[type="radio"] {
              width: 18px;
              height: 18px;
              min-height: 18px;
              margin: 0;
              accent-color: var(--orange);
            }
            .role-choice label {
              cursor: pointer;
              font-size: 0.88rem;
              font-weight: 600;
              flex: 1;
            }

            .inline-alert {
              padding: 0.65rem 0.85rem;
              border-radius: 8px;
              background: var(--danger-bg);
              border: 1px solid rgba(239, 68, 68, 0.55);
              color: #fecaca;
              font-size: 0.84rem;
              margin-bottom: 0.95rem;
            }
            .checkin-result {
              padding: 0.75rem 0.9rem;
              border-radius: 8px;
              font-size: 0.88rem;
              margin-bottom: 0.95rem;
              border: 1px solid transparent;
            }
            .checkin-ok {
              background: rgba(34, 197, 94, 0.16);
              border-color: rgba(34, 197, 94, 0.55);
              color: #dcfce7;
            }
            .checkin-fail {
              background: var(--danger-bg);
              border-color: rgba(239, 68, 68, 0.55);
              color: #fee2e2;
            }

            .dialog-actions {
              display: flex;
              justify-content: flex-end;
              align-items: center;
              gap: 0.55rem;
              margin-top: 0.5rem;
              flex-wrap: wrap;
            }

            [hidden] { display: none !important; }
""");
    }

    private static void AppendClientScript(StringBuilder sb)
    {
        sb.AppendLine("""
            (() => {
              const STORAGE_KEY = 'insait_access_api_key';
              let apiKey = sessionStorage.getItem(STORAGE_KEY) || '';
              let members = [];
              let pendingDeleteId = null;

              const tbody = document.getElementById('users-tbody');
              const filterQuery = document.getElementById('filter-query');
              const filterRole = document.getElementById('filter-role');
              const statusBanner = document.getElementById('status-banner');
              const healthPill = document.getElementById('health-pill');
              const btnOpenApiKey = document.getElementById('btn-open-apikey');
              const apiKeyLabel = document.getElementById('apikey-label');
              const btnAddUser = document.getElementById('btn-add-user');
              const modeSubtitle = document.getElementById('mode-subtitle');

              const apiKeyDialog = document.getElementById('apikey-dialog');
              const userDialog = document.getElementById('user-dialog');
              const deleteDialog = document.getElementById('delete-dialog');
              const checkinDialog = document.getElementById('checkin-dialog');

              // Seed initial read-only SSR rows so filtering works immediately even before API key unlock.
              const seedInitialRows = () => {
                const rows = tbody.querySelectorAll('tr[data-id]');
                members = Array.from(rows).map((tr) => ({
                  id: Number(tr.dataset.id),
                  name: tr.dataset.name || '',
                  email: '',
                  role: tr.dataset.role || 'Member'
                }));
              };

              // Light-dismiss fallback for browsers without native HTMLDialogElement.prototype.closedBy
              if (!('closedBy' in HTMLDialogElement.prototype)) {
                for (const dlg of document.querySelectorAll('dialog[closedby="any"]')) {
                  let pressedOutside = false;
                  const isOutside = (e) => {
                    const r = dlg.getBoundingClientRect();
                    return e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom;
                  };
                  dlg.addEventListener('pointerdown', (e) => { pressedOutside = isOutside(e); });
                  dlg.addEventListener('pointerup', (e) => {
                    if (pressedOutside && isOutside(e)) dlg.close();
                  });
                }
              }

              // Reset dialog.returnValue on close
              for (const dlg of document.querySelectorAll('dialog')) {
                dlg.addEventListener('close', () => { dlg.returnValue = ''; });
              }

              // Accessible :user-invalid + aria-invalid / aria-describedby synchronization
              const announcer = document.getElementById('sr-announcer');
              let announceTimer;
              const linkError = (el, shown) => {
                const errorId = el.dataset?.error;
                if (!errorId) return;
                const ids = (el.getAttribute('aria-describedby') || '').split(/\s+/).filter((id) => id && id !== errorId);
                if (shown) ids.push(errorId);
                if (ids.length) el.setAttribute('aria-describedby', ids.join(' '));
                else el.removeAttribute('aria-describedby');
              };

              const syncFieldValidity = (el, announce = false) => {
                if (!el || !el.matches?.('input, select, textarea')) return;
                const invalid = CSS.supports('selector(:user-invalid)')
                  ? el.matches(':user-invalid')
                  : !el.validity.valid;

                if (!CSS.supports('selector(:user-invalid)')) {
                  el.classList.toggle('user-invalid-fallback', invalid);
                  el.classList.toggle('user-valid-fallback', !invalid);
                }

                el.setAttribute('aria-invalid', invalid ? 'true' : 'false');
                linkError(el, invalid);

                if (invalid && announce && el.dataset?.error) {
                  const errNode = document.getElementById(el.dataset.error);
                  if (errNode && announcer) {
                    clearTimeout(announceTimer);
                    announcer.textContent = '';
                    announceTimer = setTimeout(() => { announcer.textContent = errNode.textContent.trim(); }, 450);
                  }
                }
              };

              document.querySelectorAll('input, select, textarea').forEach((el) => {
                el.setAttribute('aria-invalid', 'false');
              });
              document.addEventListener('blur', (e) => syncFieldValidity(e.target, true), true);
              document.addEventListener('input', (e) => {
                if (e.target?.matches?.('input, select, textarea')) syncFieldValidity(e.target, false);
              });
              document.addEventListener('invalid', (e) => syncFieldValidity(e.target, false), true);

              // Show/Hide password & secret toggles
              document.addEventListener('click', (e) => {
                const toggleBtn = e.target.closest('[data-toggle-secret]');
                if (toggleBtn) {
                  const input = document.getElementById(toggleBtn.dataset.toggleSecret);
                  if (!input) return;
                  const showing = input.type === 'text';
                  input.type = showing ? 'password' : 'text';
                  toggleBtn.setAttribute('aria-pressed', showing ? 'false' : 'true');
                  toggleBtn.textContent = showing ? 'Show' : 'Hide';
                  return;
                }

                const closeBtn = e.target.closest('[data-close-dialog]');
                if (closeBtn) {
                  const dlg = document.getElementById(closeBtn.dataset.closeDialog);
                  dlg?.close();
                }
              });

              const showBanner = (text, isError = false) => {
                statusBanner.textContent = text;
                statusBanner.className = 'banner ' + (isError ? 'banner-error' : 'banner-ok');
                statusBanner.hidden = false;
              };

              const parseErrorText = async (res, fallback) => {
                try {
                  const data = await res.json();
                  if (data?.details?.length) return data.error + ' ' + data.details.join(' ');
                  if (data?.error) return data.error;
                } catch {}
                return fallback;
              };

              const updateStats = (list) => {
                let admins = 0, managers = 0, others = 0;
                for (const u of list) {
                  const r = (u.role || '').toLowerCase();
                  if (r === 'admin') admins++;
                  else if (r === 'manager') managers++;
                  else others++;
                }
                document.getElementById('stat-total').textContent = String(list.length);
                document.getElementById('stat-admin').textContent = String(admins);
                document.getElementById('stat-manager').textContent = String(managers);
                document.getElementById('stat-member').textContent = String(others);
              };

              const setAdminUiState = (unlocked) => {
                btnAddUser.hidden = !unlocked;
                btnOpenApiKey.classList.toggle('unlocked', unlocked);
                apiKeyLabel.textContent = unlocked ? 'Admin Unlocked' : 'Unlock Admin';
                document.getElementById('btn-clear-apikey').hidden = !unlocked;
                modeSubtitle.textContent = unlocked
                  ? 'Admin mode active (X-API-Key verified) • Full CRUD enabled.'
                  : 'Read-only view • Enter X-API-Key to create, edit, or remove members.';

                document.querySelectorAll('thead .admin-col').forEach((th) => { th.hidden = !unlocked; });
              };

              const renderTable = () => {
                const q = filterQuery.value.trim().toLowerCase();
                const roleFilter = filterRole.value;
                const unlocked = Boolean(apiKey);

                const filtered = members.filter((u) => {
                  if (roleFilter && u.role !== roleFilter) return false;
                  if (!q) return true;
                  return String(u.id).includes(q) ||
                         (u.name || '').toLowerCase().includes(q) ||
                         (u.email || '').toLowerCase().includes(q);
                });

                tbody.replaceChildren();

                if (filtered.length === 0) {
                  const tr = document.createElement('tr');
                  const td = document.createElement('td');
                  td.colSpan = 5;
                  td.className = 'empty-cell';
                  td.textContent = members.length === 0
                    ? (unlocked ? 'No members registered yet. Click "+ Add Member" to create the first record.' : 'No members registered yet. Unlock Admin with your API Key to add the first member.')
                    : 'No members match your current search filter.';
                  tr.appendChild(td);
                  tbody.appendChild(tr);
                  return;
                }

                for (const u of filtered) {
                  const tr = document.createElement('tr');

                  const tdId = document.createElement('td');
                  tdId.className = 'id-cell';
                  tdId.textContent = '#' + u.id;
                  tr.appendChild(tdId);

                  const thName = document.createElement('th');
                  thName.scope = 'row';
                  thName.textContent = u.name;
                  tr.appendChild(thName);

                  const tdEmail = document.createElement('td');
                  tdEmail.className = 'admin-col';
                  tdEmail.hidden = !unlocked;
                  tdEmail.textContent = u.email || '—';
                  tr.appendChild(tdEmail);

                  const tdRole = document.createElement('td');
                  const badge = document.createElement('span');
                  const slug = ['admin', 'manager', 'guest'].includes((u.role || '').toLowerCase())
                    ? u.role.toLowerCase()
                    : 'member';
                  badge.className = 'role-badge role-' + slug;
                  badge.textContent = u.role;
                  tdRole.appendChild(badge);
                  tr.appendChild(tdRole);

                  const tdActions = document.createElement('td');
                  tdActions.className = 'admin-col actions-col';
                  tdActions.hidden = !unlocked;

                  if (unlocked) {
                    const wrap = document.createElement('div');
                    wrap.className = 'row-actions';

                    const editBtn = document.createElement('button');
                    editBtn.type = 'button';
                    editBtn.className = 'btn btn-ghost btn-xs';
                    editBtn.textContent = 'Edit';
                    editBtn.addEventListener('click', () => openEditUser(u));

                    const delBtn = document.createElement('button');
                    delBtn.type = 'button';
                    delBtn.className = 'btn btn-danger-ghost btn-xs';
                    delBtn.textContent = 'Delete';
                    delBtn.addEventListener('click', () => openDeleteUser(u));

                    wrap.append(editBtn, delBtn);
                    tdActions.appendChild(wrap);
                  }

                  tr.appendChild(tdActions);
                  tbody.appendChild(tr);
                }
              };

              const refreshHealth = async () => {
                try {
                  const res = await fetch('/health');
                  const data = await res.json();
                  const ok = res.ok && data.status === 'Healthy';
                  healthPill.className = 'status-pill ' + (ok ? 'status-ok' : 'status-bad');
                  healthPill.replaceChildren();
                  const dot = document.createElement('span');
                  dot.className = 'dot';
                  dot.setAttribute('aria-hidden', 'true');
                  healthPill.append(dot, ' ' + (ok ? 'System Healthy' : 'Storage Error'));
                } catch {}
              };

              const loadUsersWithApiKey = async (candidateKey, silent = false) => {
                const res = await fetch('/users', {
                  headers: { 'X-API-Key': candidateKey }
                });
                if (res.status === 401) {
                  apiKey = '';
                  sessionStorage.removeItem(STORAGE_KEY);
                  setAdminUiState(false);
                  renderTable();
                  if (!silent) throw new Error('Invalid API key (HTTP 401 Unauthorized).');
                  return false;
                }
                if (!res.ok) {
                  const msg = await parseErrorText(res, 'Failed to load members.');
                  throw new Error(msg);
                }
                members = await res.json();
                apiKey = candidateKey;
                sessionStorage.setItem(STORAGE_KEY, apiKey);
                setAdminUiState(true);
                updateStats(members);
                renderTable();
                return true;
              };

              // Filter events
              filterQuery.addEventListener('input', renderTable);
              filterRole.addEventListener('change', renderTable);

              // Open API Key dialog
              btnOpenApiKey.addEventListener('click', () => {
                const errBox = document.getElementById('apikey-server-error');
                errBox.hidden = true;
                const input = document.getElementById('apikey-input');
                input.value = apiKey;
                apiKeyDialog.showModal();
              });

              document.getElementById('btn-clear-apikey').addEventListener('click', () => {
                apiKey = '';
                sessionStorage.removeItem(STORAGE_KEY);
                members = members.map((u) => ({ id: u.id, name: u.name, email: '', role: u.role }));
                setAdminUiState(false);
                renderTable();
                apiKeyDialog.close();
                showBanner('Admin session locked. Switched back to read-only directory mode.');
              });

              document.getElementById('apikey-form').addEventListener('submit', async (e) => {
                e.preventDefault();
                const input = document.getElementById('apikey-input');
                const errBox = document.getElementById('apikey-server-error');
                const submitBtn = document.getElementById('btn-save-apikey');
                errBox.hidden = true;

                const candidate = input.value.trim();
                if (!candidate) {
                  input.focus();
                  return;
                }

                submitBtn.disabled = true;
                try {
                  await loadUsersWithApiKey(candidate, false);
                  apiKeyDialog.close();
                  showBanner('Admin mode unlocked. You can now add, edit, and remove members.');
                } catch (err) {
                  errBox.textContent = err.message || 'Unable to verify API key.';
                  errBox.hidden = false;
                  input.focus();
                } finally {
                  submitBtn.disabled = false;
                }
              });

              // Add / Edit Member dialog
              const resetPasswordToggle = (inputId) => {
                const input = document.getElementById(inputId);
                input.type = 'password';
                const btn = document.querySelector(`[data-toggle-secret="${inputId}"]`);
                if (btn) {
                  btn.setAttribute('aria-pressed', 'false');
                  btn.textContent = 'Show';
                }
              };

              btnAddUser.addEventListener('click', () => {
                const form = document.getElementById('user-form');
                form.reset();
                document.getElementById('user-id').value = '';
                document.getElementById('user-dialog-title').textContent = 'Add Member';
                document.getElementById('btn-submit-user').textContent = 'Create Member';

                const passInput = document.getElementById('user-password');
                passInput.required = true;
                document.getElementById('user-password-label').textContent = 'Access Password *';
                document.getElementById('user-password-hint').textContent = 'Minimum 8 characters (PBKDF2-SHA256, 600,000 iterations).';
                resetPasswordToggle('user-password');

                document.getElementById('user-server-error').hidden = true;
                userDialog.showModal();
              });

              const openEditUser = (u) => {
                const form = document.getElementById('user-form');
                form.reset();
                document.getElementById('user-id').value = String(u.id);
                document.getElementById('user-name').value = u.name;
                document.getElementById('user-email').value = u.email || '';

                const roleRadio = form.querySelector(`input[name="role"][value="${u.role}"]`);
                if (roleRadio) roleRadio.checked = true;

                document.getElementById('user-dialog-title').textContent = 'Edit Member #' + u.id;
                document.getElementById('btn-submit-user').textContent = 'Save Changes';

                const passInput = document.getElementById('user-password');
                passInput.value = '';
                passInput.required = false;
                document.getElementById('user-password-label').textContent = 'New Password (optional)';
                document.getElementById('user-password-hint').textContent = 'Leave blank to keep the current password, or enter at least 8 characters.';
                resetPasswordToggle('user-password');

                document.getElementById('user-server-error').hidden = true;
                userDialog.showModal();
              };

              document.getElementById('user-form').addEventListener('submit', async (e) => {
                e.preventDefault();
                const form = e.currentTarget;
                if (!form.checkValidity()) {
                  const firstInvalid = form.querySelector(':invalid');
                  firstInvalid?.focus();
                  return;
                }

                const idVal = document.getElementById('user-id').value;
                const isEdit = Boolean(idVal);
                const passVal = document.getElementById('user-password').value;
                const selectedRole = form.querySelector('input[name="role"]:checked')?.value || 'Member';

                const payload = {
                  name: document.getElementById('user-name').value.trim(),
                  email: document.getElementById('user-email').value.trim(),
                  role: selectedRole
                };
                if (!isEdit || passVal.length > 0) {
                  payload.password = passVal;
                }

                const errBox = document.getElementById('user-server-error');
                const submitBtn = document.getElementById('btn-submit-user');
                errBox.hidden = true;
                submitBtn.disabled = true;

                try {
                  const res = await fetch(isEdit ? `/users/${encodeURIComponent(idVal)}` : '/users', {
                    method: isEdit ? 'PUT' : 'POST',
                    headers: {
                      'Content-Type': 'application/json',
                      'X-API-Key': apiKey
                    },
                    body: JSON.stringify(payload)
                  });

                  if (!res.ok) {
                    const msg = await parseErrorText(res, `Request failed (HTTP ${res.status}).`);
                    errBox.textContent = msg;
                    errBox.hidden = false;
                    return;
                  }

                  await loadUsersWithApiKey(apiKey, true);
                  await refreshHealth();
                  userDialog.close();
                  showBanner(isEdit ? `Updated member "${payload.name}".` : `Created member "${payload.name}" (${selectedRole}).`);
                } catch {
                  errBox.textContent = 'Network error while communicating with server.';
                  errBox.hidden = false;
                } finally {
                  submitBtn.disabled = false;
                }
              });

              // Delete confirmation dialog
              const openDeleteUser = (u) => {
                pendingDeleteId = u.id;
                document.getElementById('delete-target-name').textContent = `${u.name} (#${u.id})`;
                document.getElementById('delete-server-error').hidden = true;
                deleteDialog.showModal();
              };

              document.getElementById('btn-confirm-delete').addEventListener('click', async () => {
                if (!pendingDeleteId) return;
                const btn = document.getElementById('btn-confirm-delete');
                const errBox = document.getElementById('delete-server-error');
                errBox.hidden = true;
                btn.disabled = true;

                try {
                  const res = await fetch(`/users/${encodeURIComponent(pendingDeleteId)}`, {
                    method: 'DELETE',
                    headers: { 'X-API-Key': apiKey }
                  });

                  if (!res.ok) {
                    const msg = await parseErrorText(res, `Delete failed (HTTP ${res.status}).`);
                    errBox.textContent = msg;
                    errBox.hidden = false;
                    return;
                  }

                  const deletedId = pendingDeleteId;
                  pendingDeleteId = null;
                  await loadUsersWithApiKey(apiKey, true);
                  await refreshHealth();
                  deleteDialog.close();
                  showBanner(`Member #${deletedId} removed.`);
                } catch {
                  errBox.textContent = 'Network error while deleting member.';
                  errBox.hidden = false;
                } finally {
                  btn.disabled = false;
                }
              });

              // Access Check / Pass Verification (POST /login)
              const openCheckIn = () => {
                document.getElementById('checkin-form').reset();
                resetPasswordToggle('checkin-password');
                document.getElementById('checkin-result').hidden = true;
                checkinDialog.showModal();
              };

              document.getElementById('btn-open-checkin').addEventListener('click', openCheckIn);
              document.getElementById('btn-verify-hero').addEventListener('click', openCheckIn);

              document.getElementById('checkin-form').addEventListener('submit', async (e) => {
                e.preventDefault();
                const form = e.currentTarget;
                if (!form.checkValidity()) {
                  form.querySelector(':invalid')?.focus();
                  return;
                }

                const resultBox = document.getElementById('checkin-result');
                const submitBtn = document.getElementById('btn-submit-checkin');
                resultBox.hidden = true;
                submitBtn.disabled = true;

                try {
                  const res = await fetch('/login', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                      email: document.getElementById('checkin-email').value.trim(),
                      password: document.getElementById('checkin-password').value
                    })
                  });

                  if (res.ok) {
                    const data = await res.json();
                    resultBox.className = 'checkin-result checkin-ok';
                    resultBox.textContent = `Access Granted: ${data.user.name} — Role: ${data.user.role} (ID #${data.user.id})`;
                    resultBox.hidden = false;
                  } else {
                    const msg = await parseErrorText(res, res.status === 429
                      ? 'Too many attempts (HTTP 429). Please wait 1 minute.'
                      : 'Access Denied: Invalid email or password.');
                    resultBox.className = 'checkin-result checkin-fail';
                    resultBox.textContent = msg;
                    resultBox.hidden = false;
                  }
                } catch {
                  resultBox.className = 'checkin-result checkin-fail';
                  resultBox.textContent = 'Network error while verifying credentials.';
                  resultBox.hidden = false;
                } finally {
                  submitBtn.disabled = false;
                }
              });

              // Boot
              seedInitialRows();
              refreshHealth();
              if (apiKey) {
                loadUsersWithApiKey(apiKey, true).catch(() => {});
              }
            })();
""");
    }
}
