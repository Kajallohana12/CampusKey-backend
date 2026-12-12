using System.Net;
using CampusKey.Application.Abstractions;

namespace CampusKey.Application.Auth;

/// <summary>
/// Branded CampusKey Password Reset Link email.
/// Sends a single-use, time-limited (15 min) HTTPS recovery link.
/// </summary>
public static class PasswordResetEmail
{
    public static EmailMessage CreateResetLink(
        string fullName,
        string toAddress,
        string username,
        string resetUrl)
    {
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeUsername = WebUtility.HtmlEncode(username);
        var safeToAddress = WebUtility.HtmlEncode(toAddress);
        var safeUrl = WebUtility.HtmlEncode(resetUrl);

        var text = $"""
==================================================
UNIVERSITY · SMART CAMPUS IDENTITY
CAMPUSKEY — PASSWORD RESET
==================================================

Hello {fullName},

We received a request to reset the password for your CampusKey account ({username}).

Open the secure link below to set your new password:
{resetUrl}

(Valid for 15 minutes · Single-use link)

SECURITY NOTICE:
- Account: {username} ({toAddress})
- After setting a new password, all previously signed-in sessions are automatically signed out.
- If you did not request a password reset, you can safely ignore this email.

--------------------------------------------------
CampusKey — Digital University ID (DUID)
Automated security dispatch · Please do not reply.
==================================================
""";

        var html = $"""
<!doctype html>
<html lang="en">
  <head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <meta name="color-scheme" content="light">
    <title>University · CampusKey Password Reset</title>
  </head>
  <body style="margin:0;padding:0;background-color:#F0F4FA;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#0B1B33;-webkit-font-smoothing:antialiased;">
    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:#F0F4FA;padding:40px 12px;">
      <tr>
        <td align="center">
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:580px;background-color:#ffffff;border-radius:18px;border:1px solid #DDE5F0;overflow:hidden;box-shadow:0 12px 36px rgba(10,42,102,0.08);">
            <tr>
              <td style="height:5px;background:linear-gradient(90deg, #0A2A66 0%, #1D5FE0 50%, #3B82F6 100%);"></td>
            </tr>
            <tr>
              <td style="padding:28px 34px 22px;background:#0A2A66;color:#ffffff;">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                  <tr>
                    <td valign="middle" align="left">
                      <table role="presentation" cellpadding="0" cellspacing="0" border="0">
                        <tr>
                          <td style="width:44px;height:44px;background:linear-gradient(135deg, #1D5FE0 0%, #0A2A66 100%);border:2px solid #6C9BF2;border-radius:12px;text-align:center;vertical-align:middle;color:#ffffff;font-weight:900;font-size:20px;">
                            U
                          </td>
                          <td style="padding-left:14px;vertical-align:middle;">
                            <span style="font-size:17px;font-weight:900;color:#ffffff;letter-spacing:0.8px;display:block;line-height:1.2;text-transform:uppercase;">UNIVERSITY</span>
                            <span style="font-size:11px;font-weight:700;color:#94B8F7;letter-spacing:1.2px;text-transform:uppercase;display:block;margin-top:2px;">Smart Campus Identity &bull; CampusKey</span>
                          </td>
                        </tr>
                      </table>
                    </td>
                    <td valign="middle" align="right">
                      <span style="display:inline-block;background:rgba(255,255,255,0.12);border:1px solid rgba(255,255,255,0.25);padding:5px 12px;border-radius:20px;font-size:10px;font-weight:800;letter-spacing:1px;color:#ffffff;text-transform:uppercase;">
                        PASSWORD RESET
                      </span>
                    </td>
                  </tr>
                </table>
              </td>
            </tr>
            <tr>
              <td style="padding:34px 34px 28px;">
                <h1 style="font-size:22px;font-weight:900;color:#0A2A66;margin:0 0 10px;letter-spacing:-0.4px;line-height:1.3;">
                  Reset Your CampusKey Password
                </h1>
                <p style="font-size:14.5px;line-height:1.65;color:#475569;margin:0 0 26px;">
                  Hello <strong style="color:#0A2A66;">{safeName}</strong>,<br>
                  We received a request to reset the password for your CampusKey account (<strong>{safeUsername}</strong>). Click the button below to choose a new password:
                </p>

                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background:#F5F8FD;border:1.5px solid #CBDCF5;border-radius:14px;margin:0 0 24px;text-align:center;">
                  <tr>
                    <td style="padding:28px 20px;">
                      <a href="{safeUrl}" target="_blank" rel="noopener noreferrer" style="display:inline-block;background:#1D5FE0;color:#ffffff;text-decoration:none;font-weight:800;font-size:15px;padding:14px 34px;border-radius:12px;box-shadow:0 6px 18px rgba(29,95,224,0.28);letter-spacing:0.2px;">
                        Reset Password
                      </a>
                      <div style="margin-top:16px;">
                        <span style="display:inline-block;background:#ffffff;border:1px solid #D5E2F5;border-radius:16px;padding:5px 16px;font-size:11px;font-weight:700;color:#334155;">
                          Expires in 15 minutes &bull; Single-use secure link
                        </span>
                      </div>
                    </td>
                  </tr>
                </table>

                <p style="font-size:12px;line-height:1.6;color:#64748B;margin:0 0 18px;word-break:break-all;">
                  If the button does not work, copy and open this link in your browser:<br>
                  <a href="{safeUrl}" style="color:#1D5FE0;text-decoration:underline;">{safeUrl}</a>
                </p>

                <div style="background:#FFF8E6;border:1px solid #F3D9A4;border-radius:12px;padding:14px 16px;font-size:12.5px;line-height:1.55;color:#7C4A03;margin-bottom:20px;">
                  <strong>Security Notice:</strong> Once your password is updated, all existing sessions on other devices will be signed out automatically. If you did not request this reset for <strong>{safeToAddress}</strong>, you can safely ignore this email.
                </div>

                <p style="font-size:11.5px;color:#64748B;margin:0;text-align:center;">
                  CampusKey &mdash; Digital University ID (DUID) &bull; Automated Security Dispatch
                </p>
              </td>
            </tr>
          </table>
        </td>
      </tr>
    </table>
  </body>
</html>
""";

        return new EmailMessage(
            toAddress,
            fullName,
            "Reset Your CampusKey Password — University",
            text,
            html);
    }
}
