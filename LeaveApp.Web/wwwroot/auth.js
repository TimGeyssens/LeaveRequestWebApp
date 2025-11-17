window.authLogin = async function (url, payload) {
    try {
        const res = await fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload),
            credentials: 'include'
        });
        return res.ok;
    } catch (e) {
        return false;
    }
};

window.authLogout = async function (url) {
    try {
        // Call API logout from the browser so Set-Cookie delete reaches the browser store
        await fetch(url, { method: 'POST', credentials: 'include' });
    } catch (e) { /* ignore */ }
    try {
        // Also clear any cookie on the web app domain to stop forwarding via proxy handler
        document.cookie = 'LeaveApp.Auth=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/;';
    } catch (e) { /* ignore */ }
    return true;
};

// Utility to download CSV content as a file (opens nicely in Excel)
window.downloadCsv = function (fileName, content) {
    try {
        const blob = new Blob([content], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    } catch (e) {
        console.error('downloadCsv failed', e);
    }
};
