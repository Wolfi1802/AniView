// Sendet GraphQL-Anfragen an AniList direkt aus dem Browser des Besuchers.
// Hintergrund: AniList lehnt Anfragen von der geteilten Render-IP mit HTTP 403 ab.
// Die Antwort wird unverändert an den Server zurückgegeben, dort findet das Parsen statt.
window.aniViewBrowser = {
    postGraphQl: async function (url, body, timeoutMilliseconds) {
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), timeoutMilliseconds);

        try {
            const response = await fetch(url, {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "Accept": "application/json"
                },
                body: body,
                signal: controller.signal
            });

            // Retry-After ist für fremde Origins nur lesbar, wenn AniList den Header freigibt.
            const retryAfter = parseInt(response.headers.get("Retry-After"), 10);

            return {
                status: response.status,
                retryAfterSeconds: Number.isNaN(retryAfter) ? null : retryAfter,
                body: await response.text(),
                error: null
            };
        } catch (e) {
            return {
                status: 0,
                retryAfterSeconds: null,
                body: null,
                error: e && e.name === "AbortError" ? "timeout" : "network"
            };
        } finally {
            clearTimeout(timer);
        }
    }
};
