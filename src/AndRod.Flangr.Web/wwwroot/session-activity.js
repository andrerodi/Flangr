// Tells the server that the user is active: pointer and key presses, at most once every 30 seconds.
const THROTTLE_MS = 30000;
let handler = null;

function start(dotNetRef) {
    stop();
    let last = 0;
    handler = () => {
        const now = Date.now();
        if (now - last < THROTTLE_MS) {
            return;
        }
        last = now;
        // The circuit may be gone; a failed call is not an error for the user.
        dotNetRef.invokeMethodAsync("Touch").catch(() => {});
    };
    document.addEventListener("pointerdown", handler, true);
    document.addEventListener("keydown", handler, true);
}

function stop() {
    if (handler) {
        document.removeEventListener("pointerdown", handler, true);
        document.removeEventListener("keydown", handler, true);
        handler = null;
    }
}

window.flangrSessionActivity = { start, stop };
