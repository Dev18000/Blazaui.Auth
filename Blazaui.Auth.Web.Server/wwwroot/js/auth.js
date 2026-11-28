window.blazauiAuth = window.blazauiAuth || {};

window.blazauiAuth.auth = async function (url, data) {
    const response = await fetch(url, {
        method: 'POST',
        // credentials: 'include' lets the browser store the auth cookie the server
        // sets on this response, so subsequent Blazor Server requests are authenticated.
        credentials: 'include',
        // Required by the server's CSRF check on cookie-authenticated state-changing
        // calls (currently just logout) — a cross-site form can't set this header.
        headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
        body: JSON.stringify(data)
    });

    if (response.ok) return null;

    try {
        const body = await response.json();
        if (Array.isArray(body.errors)) return body.errors.join(' ');
    } catch {
        // response body isn't JSON — fall back to the generic error message below
    }

    return 'Не удалось выполнить запрос.';
};

// Same-origin GET helper for the Home page's api/auth/me demo — a server-side HttpClient
// can't see the browser's cookie at all, so this goes through the browser's fetch instead,
// same reasoning as blazauiAuth.auth above.
window.blazauiAuth.getJson = async function (url) {
    const response = await fetch(url, { credentials: 'same-origin' });
    return response.ok ? await response.json() : null;
};

// A 401 here means "already signed out" from the caller's point of view — the cookie is
// gone (or was already invalid) either way, so both count as a successful logout. Anything
// else (network failure, 5xx) is NOT success: the caller must not act as if signed out.
window.blazauiAuth.logout = async function (url) {
    try {
        const response = await fetch(url, {
            method: 'POST',
            credentials: 'include',
            headers: { 'X-Requested-With': 'XMLHttpRequest' }
        });
        return response.ok || response.status === 401;
    } catch {
        return false;
    }
};
