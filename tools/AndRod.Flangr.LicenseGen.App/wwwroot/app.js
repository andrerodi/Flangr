// Saves text as a file through the browser's download, and copies text to the clipboard.
window.licenseGen = {
    download(fileName, text) {
        const url = URL.createObjectURL(new Blob([text], { type: "application/octet-stream" }));
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    },
    copy(text) {
        return navigator.clipboard.writeText(text);
    },
};
