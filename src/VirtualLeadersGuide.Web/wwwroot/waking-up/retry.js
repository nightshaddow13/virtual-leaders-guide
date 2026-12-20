// Polls /ready until the services behind Web answer, then sends the visitor on (ADR-0084). Plain JS, not
// Blazor: the services that are asleep may be the ones Blazor needs.
(function () {
    var BACKOFF_SECONDS = [2, 4, 8, 10];
    var GIVE_UP_MS = 3 * 60 * 1000;
    var TIPS = [
        'Tip: Pack it in, pack it out.',
        'Tip: Drink water before you feel thirsty.',
        'Tip: Know where the first-aid kit is before you need it.',
        'Tip: Keep a flashlight within reach of your sleeping bag.',
        'Tip: Put out your campfire until it is cold to the touch.',
        'Tip: Check in with your buddy at every stop.'
    ];

    var params = new URLSearchParams(window.location.search);
    var returnUrl = safeReturnUrl(params.get('returnUrl'));

    var state = window.vlgWakingUp = {
        ready: false,
        gameStarted: false,
        returnUrl: returnUrl,
        goOn: goOn
    };

    var el = {
        waiting: document.getElementById('waiting'),
        gaveUp: document.getElementById('gave-up'),
        countdown: document.getElementById('countdown'),
        tip: document.getElementById('tip'),
        tryNow: document.getElementById('try-now'),
        tryAgain: document.getElementById('try-again'),
        banner: document.getElementById('ready-banner'),
        cont: document.getElementById('continue'),
        requestId: document.getElementById('request-id')
    };

    var attempt = 0;
    var startedAt = Date.now();
    var pollTimer = null;
    var tickTimer = null;
    var nextAt = 0;
    var inFlight = false;

    // Only same-site paths: an absolute or protocol-relative URL here would make this page an open redirect.
    function safeReturnUrl(value) {
        // Browsers drop tab and newline characters inside a URL, so "/\t/evil.com" would resolve to "//evil.com".
        value = (value || '').replace(/[\t\r\n]/g, '');

        if (!value || value.charAt(0) !== '/' || value.charAt(1) === '/' || value.charAt(1) === '\\') {
            return '/';
        }

        if (value.indexOf('/waking-up.html') === 0) {
            return '/';
        }

        // Rebuilt from the parsed URL rather than passed through, so only a same-origin path can come out.
        try {
            var parsed = new URL(value, window.location.origin);
            if (parsed.origin !== window.location.origin) {
                return '/';
            }

            return parsed.pathname + parsed.search + parsed.hash;
        } catch (e) {
            return '/';
        }
    }

    function goOn() {
        window.location.replace(returnUrl);
    }

    function showCountdown() {
        if (state.ready) {
            return;
        }

        var seconds = Math.max(0, Math.ceil((nextAt - Date.now()) / 1000));
        el.countdown.textContent = inFlight ? 'Checking now…' : 'Checking again in ' + seconds + 's…';
    }

    function schedule() {
        var seconds = BACKOFF_SECONDS[Math.min(attempt, BACKOFF_SECONDS.length - 1)];
        attempt++;
        nextAt = Date.now() + seconds * 1000;
        clearTimeout(pollTimer);
        pollTimer = setTimeout(poll, seconds * 1000);
        showCountdown();
    }

    function giveUp() {
        clearTimeout(pollTimer);
        clearInterval(tickTimer);
        el.requestId.textContent = params.get('requestId') || 'unknown';
        el.waiting.hidden = true;
        el.gaveUp.hidden = false;
    }

    function ready() {
        state.ready = true;
        el.countdown.textContent = 'Camp is ready.';
        clearTimeout(pollTimer);
        clearInterval(tickTimer);

        if (!state.gameStarted) {
            goOn();
            return;
        }

        // Never navigate under a player; the banner lets them finish the run first.
        el.banner.hidden = false;
        el.cont.focus({ preventScroll: true });
    }

    function poll() {
        if (state.ready) {
            return;
        }

        if (Date.now() - startedAt >= GIVE_UP_MS) {
            giveUp();
            return;
        }

        inFlight = true;
        showCountdown();

        fetch('/ready', { cache: 'no-store' })
            .then(function (response) {
                inFlight = false;
                if (response.ok) {
                    ready();
                } else {
                    schedule();
                }
            })
            .catch(function () {
                inFlight = false;
                schedule();
            });
    }

    function restart() {
        attempt = 0;
        startedAt = Date.now();
        el.gaveUp.hidden = true;
        el.waiting.hidden = false;
        clearTimeout(pollTimer);
        clearInterval(tickTimer);
        tickTimer = setInterval(showCountdown, 1000);
        poll();
    }

    function rotateTips() {
        var index = 0;
        el.tip.textContent = TIPS[index];
        setInterval(function () {
            index = (index + 1) % TIPS.length;
            el.tip.textContent = TIPS[index];
        }, 8000);
    }

    el.tryNow.addEventListener('click', function () {
        if (inFlight) {
            return;
        }

        clearTimeout(pollTimer);
        poll();
    });
    el.tryAgain.addEventListener('click', restart);
    el.cont.addEventListener('click', goOn);

    // Space is jump, so Enter is the keyboard way to leave once the camp is ready and a game is under way.
    document.addEventListener('keydown', function (event) {
        if (event.key === 'Enter' && state.ready && state.gameStarted && !event.target.closest('button, a')) {
            goOn();
        }
    });

    rotateTips();
    restart();
})();
