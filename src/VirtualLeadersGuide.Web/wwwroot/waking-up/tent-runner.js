// Tent Runner: a one-button side-scroller on the waking-up page's canvas (ADR-0084). It never navigates; the
// page's retry script owns that, and shows a banner instead once the camp is ready and a game has started.
(function () {
    var scene = window.vlgScene;
    var wakingUp = window.vlgWakingUp;
    var canvas = document.getElementById('scene');
    var playButton = document.getElementById('play');
    var hint = document.getElementById('play-hint');
    var BEST_KEY = 'vlg-tent-runner-best';

    var GRAVITY = 1500;
    var JUMP_SPEED = -540;
    var CAMPER = { x: 70, w: 18, h: 34 };
    var OBSTACLES = [
        { kind: 'log', w: 38, h: 16 },
        { kind: 'rock', w: 24, h: 22 },
        { kind: 'raccoon', w: 32, h: 24 }
    ];

    var run = null;

    function best() {
        return parseInt(localStorage.getItem(BEST_KEY) || '0', 10) || 0;
    }

    function newRun() {
        return { y: 0, vy: 0, speed: 240, distance: 0, nextObstacle: 320, obstacles: [], crashed: false, offset: 0 };
    }

    function spawn() {
        var template = OBSTACLES[Math.floor(Math.random() * OBSTACLES.length)];
        run.obstacles.push({ kind: template.kind, w: template.w, h: template.h, x: scene.W + 20 });
        run.nextObstacle = run.distance + 260 + Math.random() * 220 + run.speed * 0.4;
    }

    function jump() {
        if (run && !run.crashed && run.y === 0) {
            run.vy = JUMP_SPEED;
        }
    }

    function update(dt) {
        if (run.crashed) {
            return;
        }

        run.speed = Math.min(520, run.speed + dt * 6);
        run.distance += run.speed * dt;
        run.offset = (run.offset + run.speed * dt) % 40;

        run.vy += GRAVITY * dt;
        run.y = Math.min(0, run.y + run.vy * dt);
        if (run.y === 0) {
            run.vy = 0;
        }

        if (run.distance >= run.nextObstacle) {
            spawn();
        }

        run.obstacles.forEach(function (obstacle) { obstacle.x -= run.speed * dt; });
        run.obstacles = run.obstacles.filter(function (obstacle) { return obstacle.x + obstacle.w > -10; });

        var top = scene.ground + run.y - CAMPER.h;
        var bottom = scene.ground + run.y;
        run.obstacles.forEach(function (obstacle) {
            var overlapsX = CAMPER.x + CAMPER.w - 4 > obstacle.x + 3 && CAMPER.x + 4 < obstacle.x + obstacle.w - 3;
            var overlapsY = bottom - 2 > scene.ground - obstacle.h && top < scene.ground;
            if (overlapsX && overlapsY) {
                run.crashed = true;
                var score = Math.floor(run.distance / 10);
                if (score > best()) {
                    localStorage.setItem(BEST_KEY, String(score));
                }
            }
        });
    }

    function drawObstacle(ctx, palette, obstacle) {
        var base = scene.ground;
        ctx.fillStyle = obstacle.kind === 'log' ? palette.tent : palette.ink;
        if (obstacle.kind === 'rock') {
            ctx.beginPath();
            ctx.ellipse(obstacle.x + obstacle.w / 2, base - obstacle.h / 2, obstacle.w / 2, obstacle.h / 2, 0, 0, Math.PI * 2);
            ctx.fill();
        } else if (obstacle.kind === 'log') {
            ctx.fillRect(obstacle.x, base - obstacle.h, obstacle.w, obstacle.h);
            ctx.fillStyle = palette.sky;
            ctx.beginPath();
            ctx.arc(obstacle.x + obstacle.w - 5, base - obstacle.h / 2, 3, 0, Math.PI * 2);
            ctx.fill();
        } else {
            ctx.fillRect(obstacle.x, base - obstacle.h + 6, obstacle.w, obstacle.h - 6);
            ctx.beginPath();
            ctx.arc(obstacle.x + 6, base - obstacle.h + 6, 7, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillRect(obstacle.x + obstacle.w - 6, base - obstacle.h, 6, 12);
            ctx.fillStyle = palette.sky;
            ctx.fillRect(obstacle.x + 3, base - obstacle.h + 3, 4, 3);
        }
    }

    function draw(ctx, palette, W, H, ground) {
        ctx.fillStyle = palette.sky;
        ctx.fillRect(0, 0, W, H);

        ctx.fillStyle = palette.star;
        for (var s = 0; s < 14; s++) {
            ctx.fillRect((s * 83) % W, 10 + ((s * 37) % 90), 2, 2);
        }

        ctx.fillStyle = palette.ground;
        ctx.fillRect(0, ground, W, H - ground);
        ctx.fillStyle = palette.rule;
        ctx.fillRect(0, ground, W, 3);
        for (var x = -run.offset; x < W; x += 40) {
            ctx.fillRect(x, ground + 14, 16, 3);
        }

        run.obstacles.forEach(function (obstacle) { drawObstacle(ctx, palette, obstacle); });

        var cy = ground + run.y;
        ctx.fillStyle = palette.accent;
        ctx.fillRect(CAMPER.x, cy - CAMPER.h + 10, CAMPER.w, CAMPER.h - 10);
        ctx.fillStyle = palette.moon;
        ctx.beginPath();
        ctx.arc(CAMPER.x + CAMPER.w / 2, cy - CAMPER.h + 5, 7, 0, Math.PI * 2);
        ctx.fill();
        var swing = run.crashed || run.y < 0 ? 0 : Math.sin(run.distance / 6) * 5;
        ctx.fillStyle = palette.ink;
        ctx.fillRect(CAMPER.x + 3 + swing, cy - 4, 5, 4);
        ctx.fillRect(CAMPER.x + CAMPER.w - 8 - swing, cy - 4, 5, 4);

        ctx.fillStyle = palette.ink;
        ctx.font = '600 16px system-ui, sans-serif';
        ctx.textAlign = 'right';
        ctx.fillText('Score ' + Math.floor(run.distance / 10) + '   Best ' + best(), W - 12, 24);

        if (run.crashed) {
            ctx.textAlign = 'center';
            ctx.font = '700 22px system-ui, sans-serif';
            ctx.fillText('Tap to run again', W / 2, 90);
            ctx.font = '14px system-ui, sans-serif';
            ctx.fillText('Esc to go back to the campfire', W / 2, 114);
        }
    }

    function start() {
        run = newRun();
        wakingUp.gameStarted = true;
        scene.game = { update: update, draw: draw };
        playButton.hidden = true;
        hint.hidden = true;
        scene.setMode('game');
    }

    function leaveGame() {
        scene.setMode('ambience');
        hint.hidden = scene.reduceMotion;
        playButton.hidden = !scene.reduceMotion;
    }

    function isInteractiveTarget(target) {
        return !!(target && target.closest && target.closest('button, a, input, select, textarea'));
    }

    document.addEventListener('keydown', function (event) {
        if (event.ctrlKey || event.metaKey || event.altKey || event.key === 'Tab' || event.key === 'Shift'
            || event.key === 'Control' || event.key === 'Alt' || event.key === 'Meta' || /^F\d+$/.test(event.key)) {
            return;
        }

        if (scene.mode === 'game') {
            if (event.key === 'Escape') {
                leaveGame();
            } else if (event.key === ' ' || event.key === 'ArrowUp') {
                if (!isInteractiveTarget(event.target)) {
                    event.preventDefault();
                }
                if (run.crashed) {
                    run = newRun();
                } else {
                    jump();
                }
            }
            return;
        }

        // Reduced motion: no surprise game; the Play button is the way in.
        if (!scene.reduceMotion && !isInteractiveTarget(event.target)) {
            event.preventDefault();
            start();
        }
    });

    canvas.addEventListener('pointerdown', function (event) {
        event.preventDefault();
        if (scene.mode === 'game') {
            if (run.crashed) {
                run = newRun();
            } else {
                jump();
            }
        } else if (!scene.reduceMotion) {
            start();
        }
    });

    playButton.addEventListener('click', start);

    function syncMotionPreference() {
        if (scene.mode === 'ambience') {
            hint.hidden = scene.reduceMotion;
            playButton.hidden = !scene.reduceMotion;
        }
    }

    window.matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change', syncMotionPreference);
    syncMotionPreference();

    // waking-up.html?play=1 opens straight into the game. Not under reduced motion: the Play button stays the way in.
    if (new URLSearchParams(window.location.search).has('play') && !scene.reduceMotion) {
        start();
    }
})();
