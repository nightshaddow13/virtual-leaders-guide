// The campfire ambience, and the one canvas loop Tent Runner also draws on (ADR-0084). Everything is drawn from
// canvas shapes coloured by the --vlg-* tokens, so it follows the theme with no image assets.
(function () {
    var canvas = document.getElementById('scene');
    var ctx = canvas.getContext('2d');
    var W = canvas.width;
    var H = canvas.height;
    var GROUND = 190;
    var reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    var dpr = Math.min(window.devicePixelRatio || 1, 2);

    var palette = {};
    var TOKENS = {
        sky: '--vlg-canvas-sunk', ground: '--vlg-surface-raised', rule: '--vlg-line-strong', tree: '--vlg-pine', tent: '--vlg-clay',
        fire: '--vlg-campfire', flame: '--vlg-amber', smoke: '--vlg-ink-faint', star: '--vlg-ink-muted',
        moon: '--vlg-amber', ink: '--vlg-ink-strong', accent: '--vlg-moss'
    };

    function readPalette() {
        var style = getComputedStyle(document.documentElement);
        Object.keys(TOKENS).forEach(function (key) {
            palette[key] = style.getPropertyValue(TOKENS[key]).trim() || '#888';
        });
    }

    var scene = window.vlgScene = {
        ctx: ctx, view: { W: W, H: H, ground: GROUND, k: 1 }, palette: palette,
        mode: 'ambience', game: null, reduceMotion: reduceMotion.matches,
        setMode: setMode, ensureLoop: ensureLoop, redraw: redraw
    };

    var stars = [];
    for (var i = 0; i < 28; i++) {
        stars.push({ x: (i * 97) % W, y: 8 + ((i * 53) % 110), r: 0.8 + (i % 3) * 0.5, phase: i });
    }

    var smoke = [];
    var raf = 0;
    var last = 0;

    // The ambience is a fixed 640x240 card. The game fills the whole viewport: the world is scaled to fit
    // the viewport's height or width (whichever is tighter) and its logical size follows the viewport's shape.
    function sizeCanvas() {
        var view = scene.view;
        if (scene.mode === 'game') {
            var cssW = window.innerWidth;
            var cssH = window.innerHeight;
            var k = Math.max(1, Math.min(cssH / 260, cssW / 320));
            view.k = k;
            view.W = cssW / k;
            view.H = cssH / k;
            view.ground = Math.round(view.H * 0.78);
            canvas.width = Math.round(cssW * dpr);
            canvas.height = Math.round(cssH * dpr);
            ctx.setTransform(dpr * k, 0, 0, dpr * k, 0, 0);
        } else {
            view.k = 1;
            view.W = W;
            view.H = H;
            view.ground = GROUND;
            canvas.width = W * dpr;
            canvas.height = H * dpr;
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        }
    }

    function setMode(mode) {
        scene.mode = mode;
        document.body.setAttribute('data-scene', mode);
        window.scrollTo(0, 0);
        sizeCanvas();
        ensureLoop();
        redraw();
    }

    function tree(x, h) {
        ctx.fillStyle = palette.tree;
        ctx.beginPath();
        ctx.moveTo(x, GROUND - h);
        ctx.lineTo(x - h * 0.28, GROUND);
        ctx.lineTo(x + h * 0.28, GROUND);
        ctx.closePath();
        ctx.fill();
    }

    function tent(x) {
        ctx.fillStyle = palette.tent;
        ctx.beginPath();
        ctx.moveTo(x, GROUND - 46);
        ctx.lineTo(x - 38, GROUND);
        ctx.lineTo(x + 38, GROUND);
        ctx.closePath();
        ctx.fill();
        ctx.fillStyle = palette.sky;
        ctx.beginPath();
        ctx.moveTo(x, GROUND - 24);
        ctx.lineTo(x - 11, GROUND);
        ctx.lineTo(x + 11, GROUND);
        ctx.closePath();
        ctx.fill();
    }

    function drawSky(t) {
        ctx.fillStyle = palette.sky;
        ctx.fillRect(0, 0, W, H);

        ctx.fillStyle = palette.star;
        stars.forEach(function (star) {
            ctx.globalAlpha = 0.5 + 0.5 * Math.sin(t / 700 + star.phase);
            ctx.beginPath();
            ctx.arc(star.x, star.y, star.r, 0, Math.PI * 2);
            ctx.fill();
        });
        ctx.globalAlpha = 1;

        ctx.fillStyle = palette.moon;
        ctx.beginPath();
        ctx.arc(540, 44, 18, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = palette.sky;
        ctx.beginPath();
        ctx.arc(548, 40, 16, 0, Math.PI * 2);
        ctx.fill();
    }

    function drawGround() {
        ctx.fillStyle = palette.ground;
        ctx.fillRect(0, GROUND, W, H - GROUND);
        ctx.fillStyle = palette.rule;
        ctx.fillRect(0, GROUND, W, 3);
    }

    function drawFire(t) {
        var cx = 320;
        var flicker = reduceMotion.matches ? 0 : Math.sin(t / 90) * 3 + Math.sin(t / 53) * 2;

        ctx.fillStyle = palette.ink;
        ctx.fillRect(cx - 26, GROUND - 6, 52, 7);

        ctx.fillStyle = palette.fire;
        ctx.beginPath();
        ctx.moveTo(cx, GROUND - 52 - flicker);
        ctx.quadraticCurveTo(cx + 24, GROUND - 20, cx + 18, GROUND - 6);
        ctx.lineTo(cx - 18, GROUND - 6);
        ctx.quadraticCurveTo(cx - 24, GROUND - 20, cx, GROUND - 52 - flicker);
        ctx.fill();

        ctx.fillStyle = palette.flame;
        ctx.beginPath();
        ctx.moveTo(cx, GROUND - 32 - flicker / 2);
        ctx.quadraticCurveTo(cx + 12, GROUND - 14, cx + 8, GROUND - 6);
        ctx.lineTo(cx - 8, GROUND - 6);
        ctx.quadraticCurveTo(cx - 12, GROUND - 14, cx, GROUND - 32 - flicker / 2);
        ctx.fill();

        ctx.fillStyle = palette.smoke;
        smoke.forEach(function (puff) {
            ctx.globalAlpha = Math.max(0, puff.life) * 0.5;
            ctx.beginPath();
            ctx.arc(puff.x, puff.y, puff.r, 0, Math.PI * 2);
            ctx.fill();
        });
        ctx.globalAlpha = 1;
    }

    function stepSmoke(dt) {
        if (Math.random() < dt * 4) {
            smoke.push({ x: 318 + Math.random() * 6, y: GROUND - 56, r: 4, life: 1 });
        }

        smoke.forEach(function (puff) {
            puff.y -= dt * 28;
            puff.x += dt * 8;
            puff.r += dt * 4;
            puff.life -= dt * 0.35;
        });
        smoke = smoke.filter(function (puff) { return puff.life > 0; });
    }

    function drawAmbience(t) {
        drawSky(t);
        drawGround();
        tree(70, 90);
        tree(120, 64);
        tent(200);
        drawFire(t);
        tent(450);
        tree(530, 100);
        tree(585, 70);
    }

    function redraw(t) {
        readPalette();
        if (scene.mode === 'game' && scene.game) {
            scene.game.draw(ctx, palette, scene.view.W, scene.view.H, scene.view.ground);
        } else {
            drawAmbience(t || 0);
        }
    }

    function frame(now) {
        raf = 0;
        var dt = Math.min(0.05, (now - last) / 1000 || 0);
        last = now;

        if (scene.mode === 'game' && scene.game) {
            scene.game.update(dt);
            scene.game.draw(ctx, palette, scene.view.W, scene.view.H, scene.view.ground);
        } else {
            stepSmoke(dt);
            drawAmbience(now);
        }

        ensureLoop();
    }

    // Under reduced motion the ambience is one still frame; only a running game animates.
    function ensureLoop() {
        var wantsMotion = scene.mode === 'game' || !reduceMotion.matches;
        if (wantsMotion && !raf && !document.hidden) {
            last = performance.now();
            raf = requestAnimationFrame(frame);
        }
    }

    new MutationObserver(function () { readPalette(); redraw(performance.now()); })
        .observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', function () { redraw(performance.now()); });
    reduceMotion.addEventListener('change', function () { scene.reduceMotion = reduceMotion.matches; ensureLoop(); redraw(performance.now()); });
    document.addEventListener('visibilitychange', ensureLoop);

    window.addEventListener('resize', function () {
        if (scene.mode === 'game') {
            sizeCanvas();
            redraw(performance.now());
        }
    });

    readPalette();
    sizeCanvas();
    redraw(0);
    ensureLoop();
})();
