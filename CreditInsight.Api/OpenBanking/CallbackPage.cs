using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Api.OpenBanking;

/// <summary>
/// The page the applicant's browser lands on when Enable Banking returns to the callback: a Danish, Keyhole-styled
/// confirmation of what just happened and what comes next. It never shows analysis results or bank data; those are
/// for Keyhole, not the applicant.
/// </summary>
/// <remarks>
/// The page is static apart from the escaped first name, carries no script, and loads only the self-hosted Sora font,
/// so the applicant's browser contacts no third party. It is not cached, because it may hold the applicant's name.
/// </remarks>
internal sealed class CallbackPage : IResult
{
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    private readonly int _statusCode;
    private readonly string _html;

    private CallbackPage(int statusCode, string title, string body)
    {
        _statusCode = statusCode;
        _html = $"""
            <!doctype html>
            <html lang="da">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <title>{Encoder.Encode(title)} · Keyhole</title>
            <style>{Css}</style>
            </head>
            <body>
            <main class="card">
            <p class="wordmark">keyhole</p>
            {body}
            <footer>Keyhole ApS er under tilsyn af Finanstilsynet.</footer>
            </main>
            </body>
            </html>
            """;
    }

    /// <summary>The bank data was received. Also used when a later step failed, because the applicant's part is done
    /// and Keyhole can analyse the stored data again; the status code still tells monitoring what happened.</summary>
    public static CallbackPage Received(string? accountHolderName, int transactionLookbackDays, int statusCode = 200)
    {
        var firstName = AccountHolderName.FirstName(accountHolderName);
        var heading = firstName is null ? "Tak for dine oplysninger" : $"Tak, {Encoder.Encode(firstName)}";
        return new CallbackPage(statusCode, "Bankoplysninger modtaget", $"""
            <div class="icon icon-done" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M5 12.5l4.5 4.5L19 7.5"/></svg></div>
            <p class="badge">Bankoplysninger modtaget</p>
            <h1>{heading}</h1>
            <p class="lead">Din bank har sendt dine kontooplysninger og transaktioner fra de seneste {transactionLookbackDays} dage
            sikkert til Keyhole. Du skal ikke gøre mere lige nu.</p>
            <h2>Det sker nu</h2>
            <ol class="steps">
            <li><strong>Vi gennemgår dine oplysninger</strong><span>Oplysningerne indgår i behandlingen af din ansøgning hos Keyhole.</span></li>
            <li><strong>Du hører fra os</strong><span>Vi kontakter dig, når vi har gennemgået dine oplysninger, eller hvis vi har brug for mere fra dig.</span></li>
            </ol>
            <p class="note">Du kan lukke dette vindue.</p>
            """);
    }

    /// <summary>The state is unknown, expired or already used, for example when the page is reloaded.</summary>
    public static CallbackPage Expired() => Problem(
        StatusCodes.Status400BadRequest,
        "Linket er ikke længere gyldigt",
        "Forbindelsen til din bank kunne ikke bekræftes, fordi linket er udløbet eller allerede er brugt. " +
        "Har du allerede delt dine bankoplysninger, behøver du ikke gøre mere. Ellers skal du starte forbindelsen " +
        "igen fra det link, du har fået af Keyhole.",
        reference: null);

    /// <summary>The applicant cancelled at the bank, or the bank returned no authorization.</summary>
    public static CallbackPage NotCompleted() => Problem(
        StatusCodes.Status400BadRequest,
        "Bankforbindelsen blev ikke gennemført",
        "Der er ikke delt nogen oplysninger med Keyhole. Vil du fortsætte, skal du starte forbindelsen igen fra " +
        "det link, du har fået af Keyhole.",
        reference: null);

    /// <summary>The bank data could not be retrieved or stored, so nothing was received.</summary>
    public static CallbackPage NotReceived(int statusCode, Guid reference) => Problem(
        statusCode,
        "Vi kunne ikke modtage dine oplysninger",
        "Der opstod en fejl, så dine bankoplysninger blev ikke modtaget. Prøv igen om lidt fra det link, du har " +
        "fået af Keyhole. Sker det igen, er du velkommen til at kontakte os og oplyse referencen nedenfor.",
        reference);

    public Task ExecuteAsync(HttpContext httpContext)
    {
        var response = httpContext.Response;
        response.StatusCode = _statusCode;
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
        return response.WriteAsync(_html, Encoding.UTF8, httpContext.RequestAborted);
    }

    private static CallbackPage Problem(int statusCode, string title, string message, Guid? reference)
    {
        var referenceLine = reference is null
            ? ""
            : $"<p class=\"reference\">Reference: <code>{reference}</code></p>";
        return new CallbackPage(statusCode, title, $"""
            <div class="icon icon-problem" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M12 7v6M12 17h.01"/></svg></div>
            <h1>{Encoder.Encode(title)}</h1>
            <p class="lead">{Encoder.Encode(message)}</p>
            {referenceLine}
            """);
    }

    // Browsers turn CRLF into LF before hashing an inline style for the CSP, so the stylesheet is served, and hashed,
    // with LF whatever line endings this file was checked out with.
    private static readonly string Css = Styles.ReplaceLineEndings("\n");

    // Keyhole tenant tokens (keyhole-brand-identity design-tokens.md); Sora is self-hosted from wwwroot/fonts.
    private const string Styles = """
        @font-face{font-family:Sora;font-style:normal;font-weight:100 800;font-display:swap;src:url(/fonts/sora-latin.woff2) format("woff2")}
        :root{--background:#fff;--foreground:#171717;--border:#d3d3d3;--muted:#f9f9f9;--muted-foreground:#737373;--primary:#e8466f;--primary-foreground:#fff;--secondary:#e5f7a7;--secondary-foreground:#323d0a;color-scheme:light dark}
        @media (prefers-color-scheme:dark){:root{--background:#171717;--foreground:#f9f9f9;--border:#404040;--muted:#262626;--muted-foreground:#a2a2a2}}
        *{box-sizing:border-box;margin:0}
        body{min-height:100vh;display:flex;align-items:center;justify-content:center;padding:24px 16px;background:var(--muted);color:var(--foreground);font:400 16px/24px Sora,system-ui,sans-serif}
        .card{width:100%;max-width:560px;background:var(--background);border:1px solid var(--border);border-radius:24px;padding:40px}
        .wordmark{font-weight:800;font-size:20px;letter-spacing:-.02em;color:var(--primary);margin-bottom:40px}
        .icon{width:56px;height:56px;border-radius:50%;display:flex;align-items:center;justify-content:center;margin-bottom:24px}
        .icon svg{width:28px;height:28px;fill:none;stroke-width:2.5;stroke-linecap:round;stroke-linejoin:round}
        .icon-done{background:var(--primary)}.icon-done svg{stroke:var(--primary-foreground)}
        .icon-problem{background:var(--muted);border:1px solid var(--border)}.icon-problem svg{stroke:var(--foreground)}
        .badge{display:inline-block;background:var(--secondary);color:var(--secondary-foreground);font-weight:600;font-size:12px;line-height:16px;padding:4px 12px;border-radius:999px;margin-bottom:16px}
        h1{font-weight:800;font-size:36px;line-height:40px;letter-spacing:-.02em;margin-bottom:16px}
        .lead{font-size:18px;line-height:28px}
        h2{font-weight:600;font-size:14px;line-height:20px;color:var(--muted-foreground);margin:40px 0 16px}
        .steps{list-style:none;padding:0;counter-reset:step}
        .steps li{counter-increment:step;position:relative;padding:0 0 20px 48px}
        .steps li:before{content:counter(step);position:absolute;left:0;top:0;width:32px;height:32px;border-radius:50%;background:var(--muted);border:1px solid var(--border);font-weight:600;font-size:14px;display:flex;align-items:center;justify-content:center}
        .steps strong{display:block;font-weight:600;padding-top:4px}
        .steps span{display:block;color:var(--muted-foreground)}
        .note{margin-top:12px;font-weight:600}
        .reference{margin-top:24px;font-size:14px;line-height:20px;color:var(--muted-foreground)}
        .reference code{font-family:ui-monospace,Consolas,monospace;color:var(--foreground);word-break:break-all}
        footer{margin-top:40px;padding-top:24px;border-top:1px solid var(--border);font-size:12px;line-height:16px;color:var(--muted-foreground)}
        @media (max-width:480px){.card{padding:28px 20px;border-radius:20px}h1{font-size:30px;line-height:36px}.wordmark{margin-bottom:32px}}
        """;

    // No script may run; the inline stylesheet is allowed by its hash and the font only from this origin.
    private static readonly string ContentSecurityPolicy =
        "default-src 'none'; " +
        $"style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Css)))}'; " +
        "font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
}
