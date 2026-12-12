using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusKey.Api.Controllers;

/// <summary>
/// Serves the self-contained CampusKey Password Reset web page at /reset-password
/// so students clicking the email reset link from any phone or laptop browser can
/// immediately set a new password directly against the live HTTPS server.
/// </summary>
[ApiController]
[AllowAnonymous]
public sealed class ResetPasswordPageController : ControllerBase
{
    [HttpGet("/reset-password")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public ContentResult GetResetPasswordPage()
    {
        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        return Content(PageHtml, "text/html; charset=utf-8");
    }

    private const string PageHtml = """
<!doctype html>
<html lang="en">
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>Reset Password · CampusKey</title>
    <style>
      :root {
        --navy: #0A2A66;
        --navy-deep: #071E4B;
        --blue: #1D5FE0;
        --blue-dark: #1749B8;
        --blue-soft: #EDF3FE;
        --bg: #F5F8FD;
        --card: #FFFFFF;
        --text: #0B1B33;
        --muted: #5B6B85;
        --line: #E3EAF4;
        --success: #047857;
        --success-bg: #ECFDF5;
        --success-border: #A7F3D0;
        --danger: #B91C1C;
        --danger-bg: #FEF2F2;
        --danger-border: #FECACA;
      }
      * { box-sizing: border-box; }
      body {
        margin: 0;
        min-height: 100vh;
        font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
        background: radial-gradient(circle at top right, #E6EEFC 0%, var(--bg) 52%);
        color: var(--text);
        display: flex;
        align-items: center;
        justify-content: center;
        padding: 20px 14px;
      }
      .shell {
        width: 100%;
        max-width: 440px;
        background: var(--card);
        border: 1px solid var(--line);
        border-radius: 20px;
        overflow: hidden;
        box-shadow: 0 20px 50px rgba(10, 42, 102, 0.10);
      }
      .top-bar {
        height: 5px;
        background: linear-gradient(90deg, var(--navy) 0%, var(--blue) 55%, #3B82F6 100%);
      }
      .header {
        background: linear-gradient(135deg, var(--navy-deep) 0%, var(--navy) 65%, #123D91 100%);
        color: #FFFFFF;
        padding: 24px 26px;
        display: flex;
        align-items: center;
        gap: 14px;
      }
      .crest {
        width: 44px;
        height: 44px;
        border-radius: 12px;
        background: linear-gradient(135deg, #1D5FE0 0%, #0A2A66 100%);
        border: 2px solid rgba(255, 255, 255, 0.35);
        display: grid;
        place-items: center;
        font-weight: 900;
        font-size: 20px;
        flex-shrink: 0;
      }
      .brand-title {
        font-size: 18px;
        font-weight: 800;
        letter-spacing: -0.02em;
        line-height: 1.15;
      }
      .brand-sub {
        font-size: 11px;
        font-weight: 700;
        letter-spacing: 0.1em;
        text-transform: uppercase;
        color: #93C5FD;
        margin-top: 2px;
      }
      .body {
        padding: 28px 26px 26px;
      }
      h1 {
        margin: 0 0 6px;
        font-size: 21px;
        font-weight: 800;
        color: var(--navy);
        letter-spacing: -0.02em;
      }
      .sub {
        margin: 0 0 20px;
        font-size: 13.5px;
        line-height: 1.55;
        color: var(--muted);
      }
      .account-pill {
        display: inline-flex;
        align-items: center;
        gap: 8px;
        padding: 7px 12px;
        border-radius: 999px;
        background: var(--blue-soft);
        border: 1px solid #C7DCFC;
        color: var(--navy);
        font-size: 12.5px;
        font-weight: 700;
        margin-bottom: 18px;
      }
      .dot {
        width: 8px;
        height: 8px;
        border-radius: 50%;
        background: #10B981;
      }
      .field {
        margin-bottom: 15px;
      }
      label {
        display: block;
        font-size: 12.5px;
        font-weight: 700;
        color: var(--navy);
        margin-bottom: 6px;
      }
      .pw-wrap {
        position: relative;
        display: flex;
        align-items: center;
      }
      input {
        width: 100%;
        padding: 12px 66px 12px 14px;
        border: 1.5px solid var(--line);
        border-radius: 12px;
        font-size: 14.5px;
        color: var(--text);
        background: #FAFBFD;
        outline: none;
        transition: border-color 0.15s, background-color 0.15s;
      }
      input:focus {
        border-color: var(--blue);
        background: #FFFFFF;
      }
      .toggle {
        position: absolute;
        right: 10px;
        border: none;
        background: var(--blue-soft);
        color: var(--blue);
        font-size: 11.5px;
        font-weight: 800;
        padding: 5px 10px;
        border-radius: 999px;
        cursor: pointer;
      }
      .hint {
        font-size: 12px;
        color: var(--muted);
        margin: -4px 0 18px;
        line-height: 1.5;
      }
      .btn {
        width: 100%;
        border: none;
        border-radius: 12px;
        background: var(--blue);
        color: #FFFFFF;
        font-size: 15px;
        font-weight: 800;
        padding: 13px 18px;
        cursor: pointer;
        box-shadow: 0 8px 20px rgba(29, 95, 224, 0.24);
        transition: background-color 0.15s, opacity 0.15s;
      }
      .btn:hover:not(:disabled) { background: var(--blue-dark); }
      .btn:disabled { opacity: 0.6; cursor: not-allowed; }
      .alert {
        border-radius: 12px;
        padding: 12px 14px;
        font-size: 13px;
        line-height: 1.5;
        font-weight: 600;
        margin-bottom: 16px;
      }
      .alert-error {
        background: var(--danger-bg);
        border: 1px solid var(--danger-border);
        color: var(--danger);
      }
      .status-box {
        text-align: center;
        padding: 10px 4px;
      }
      .status-icon {
        width: 58px;
        height: 58px;
        border-radius: 50%;
        margin: 0 auto 16px;
        display: grid;
        place-items: center;
        font-size: 28px;
        font-weight: 900;
      }
      .status-icon.ok {
        background: var(--success-bg);
        border: 2px solid var(--success-border);
        color: var(--success);
      }
      .status-icon.err {
        background: var(--danger-bg);
        border: 2px solid var(--danger-border);
        color: var(--danger);
      }
      .status-icon.load {
        background: var(--blue-soft);
        border: 2px solid #C7DCFC;
        color: var(--blue);
      }
      .footer {
        border-top: 1px solid var(--line);
        padding: 14px 26px;
        background: #FAFBFD;
        text-align: center;
        font-size: 11.5px;
        color: var(--muted);
      }
      .hidden { display: none; }
    </style>
  </head>
  <body>
    <main class="shell">
      <div class="top-bar"></div>
      <header class="header">
        <div class="crest">U</div>
        <div>
          <div class="brand-title">CampusKey</div>
          <div class="brand-sub">University · Password Recovery</div>
        </div>
      </header>

      <section class="body">
        <div id="view-loading" class="status-box">
          <div class="status-icon load">…</div>
          <h1>Verifying Reset Link</h1>
          <p class="sub" style="margin-bottom:0;">Please wait while we verify your secure password reset link.</p>
        </div>

        <div id="view-invalid" class="status-box hidden">
          <div class="status-icon err">!</div>
          <h1>Reset Link Unavailable</h1>
          <p id="invalid-msg" class="sub" style="margin-bottom:0;">This password reset link is invalid or has expired. Please open CampusKey and tap Forgot Password again.</p>
        </div>

        <form id="view-form" class="hidden" novalidate>
          <h1>Create New Password</h1>
          <p class="sub">Enter a strong new password for your CampusKey account.</p>

          <div id="account-pill" class="account-pill hidden">
            <span class="dot"></span>
            <span id="account-label"></span>
          </div>

          <div id="form-error" class="alert alert-error hidden"></div>

          <div class="field">
            <label for="new-pw">New Password</label>
            <div class="pw-wrap">
              <input id="new-pw" type="password" autocomplete="new-password" placeholder="Enter new password" required />
              <button type="button" class="toggle" data-target="new-pw">Show</button>
            </div>
          </div>

          <div class="field">
            <label for="confirm-pw">Confirm New Password</label>
            <div class="pw-wrap">
              <input id="confirm-pw" type="password" autocomplete="new-password" placeholder="Re-enter new password" required />
              <button type="button" class="toggle" data-target="confirm-pw">Show</button>
            </div>
          </div>

          <p class="hint">Use at least 8 characters with a mix of letters and numbers.</p>

          <button id="submit-btn" type="submit" class="btn">Set New Password</button>
        </form>

        <div id="view-success" class="status-box hidden">
          <div class="status-icon ok">&#10003;</div>
          <h1>Password Updated!</h1>
          <p class="sub" style="margin-bottom:0;">
            Your CampusKey password has been changed and all previous sessions have been signed out. You can now close this page and sign in on the CampusKey app or web portal.
          </p>
        </div>
      </section>

      <footer class="footer">
        CampusKey — Digital University ID (DUID) · Encrypted Recovery
      </footer>
    </main>

    <script>
      (function () {
        var params = new URLSearchParams(window.location.search);
        var tokenId = (params.get('id') || '').trim();
        var secret = (params.get('s') || '').trim();

        // Strip secret token parameters from the browser URL bar immediately
        if (window.history && window.history.replaceState) {
          window.history.replaceState({}, document.title, window.location.pathname);
        }

        var viewLoading = document.getElementById('view-loading');
        var viewInvalid = document.getElementById('view-invalid');
        var invalidMsg = document.getElementById('invalid-msg');
        var viewForm = document.getElementById('view-form');
        var viewSuccess = document.getElementById('view-success');
        var accountPill = document.getElementById('account-pill');
        var accountLabel = document.getElementById('account-label');
        var formError = document.getElementById('form-error');
        var newPw = document.getElementById('new-pw');
        var confirmPw = document.getElementById('confirm-pw');
        var submitBtn = document.getElementById('submit-btn');

        function showView(el) {
          [viewLoading, viewInvalid, viewForm, viewSuccess].forEach(function (v) {
            v.classList.add('hidden');
          });
          el.classList.remove('hidden');
        }

        function showError(msg) {
          formError.textContent = msg;
          formError.classList.remove('hidden');
        }

        document.querySelectorAll('.toggle').forEach(function (btn) {
          btn.addEventListener('click', function () {
            var input = document.getElementById(btn.getAttribute('data-target'));
            var showing = input.type === 'text';
            input.type = showing ? 'password' : 'text';
            btn.textContent = showing ? 'Show' : 'Hide';
          });
        });

        if (!tokenId || !secret) {
          invalidMsg.textContent = 'This password reset link is incomplete or invalid. Please open CampusKey and tap Forgot Password to request a new link.';
          showView(viewInvalid);
          return;
        }

        fetch('/api/v1/auth/verify-reset-link', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
          body: JSON.stringify({ tokenId: tokenId, secret: secret })
        })
          .then(function (res) {
            return res.json().catch(function () { return null; }).then(function (data) {
              return { ok: res.ok, data: data };
            });
          })
          .then(function (result) {
            if (!result.ok) {
              var msg = (result.data && result.data.error && result.data.error.message) || 'This reset link is invalid or has expired.';
              invalidMsg.textContent = msg;
              showView(viewInvalid);
              return;
            }
            var label = result.data.fullName
              ? result.data.fullName + ' · ' + result.data.username
              : result.data.username;
            if (label) {
              accountLabel.textContent = label;
              accountPill.classList.remove('hidden');
            }
            showView(viewForm);
            newPw.focus();
          })
          .catch(function () {
            invalidMsg.textContent = 'Could not reach CampusKey server. Please check your internet connection and try opening the link again.';
            showView(viewInvalid);
          });

        viewForm.addEventListener('submit', function (e) {
          e.preventDefault();
          formError.classList.add('hidden');

          var p1 = newPw.value;
          var p2 = confirmPw.value;
          if (p1.length < 8 || !/[A-Za-z]/.test(p1) || !/[0-9]/.test(p1)) {
            showError('Password must be at least 8 characters and include both letters and numbers.');
            return;
          }
          if (p1 !== p2) {
            showError('New password and confirmation do not match.');
            return;
          }

          submitBtn.disabled = true;
          submitBtn.textContent = 'Updating Password...';

          fetch('/api/v1/auth/reset-password', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
            body: JSON.stringify({ tokenId: tokenId, secret: secret, newPassword: p1 })
          })
            .then(function (res) {
              return res.json().catch(function () { return null; }).then(function (data) {
                return { ok: res.ok, data: data };
              });
            })
            .then(function (result) {
              if (!result.ok) {
                var err = result.data && result.data.error;
                var msg = (err && err.message) || 'Could not reset password. Please try again.';
                if (err && Array.isArray(err.details) && err.details.length) {
                  msg += ' ' + err.details.join(' ');
                }
                showError(msg);
                submitBtn.disabled = false;
                submitBtn.textContent = 'Set New Password';
                return;
              }
              showView(viewSuccess);
            })
            .catch(function () {
              showError('Network error. Please check your internet connection and try again.');
              submitBtn.disabled = false;
              submitBtn.textContent = 'Set New Password';
            });
        });
      })();
    </script>
  </body>
</html>
""";
}
