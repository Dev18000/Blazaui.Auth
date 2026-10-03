window.blazauiAuth = window.blazauiAuth || {};

window.blazauiAuth.auth = async function (url, data) {
    const response = await fetch(url, {
        method: 'POST',
        // credentials: 'include' lets the browser store the auth cookie the server
        // sets on this response, so subsequent Blazor Server requests are authenticated.
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(data)
    });

    if (response.ok) return null;

    try {
        const body = await response.json();
        if (body.errors) return body.errors.join(' ');
        if (body.error) return body.error;
    } catch {
        // response body isn't JSON — fall back to the generic error message below
    }

    return 'Не удалось выполнить запрос.';
};
