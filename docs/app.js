(function () {
  'use strict';

  var prefersReducedMotion = function () {
    return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  };

  /* ── 1. Theme Toggle ─────────────────────────────────────── */
  var themeBtn = document.getElementById('theme-toggle');
  var themeLabel = document.getElementById('theme-label');
  var themeIcon = document.getElementById('theme-icon');
  var THEME_CYCLE = ['auto', 'light', 'dark'];
  var THEME_META = {
    auto: { label: 'Auto', icon: '◐' },
    light: { label: 'Light', icon: '☀' },
    dark: { label: 'Dark', icon: '☾' }
  };

  function currentThemeMode() {
    var attr = document.documentElement.getAttribute('data-theme');
    return (attr === 'light' || attr === 'dark') ? attr : 'auto';
  }

  function renderThemeButton(mode) {
    if (!themeBtn || !themeLabel || !themeIcon) return;
    var meta = THEME_META[mode] || THEME_META.auto;
    themeLabel.textContent = meta.label;
    themeIcon.textContent = meta.icon;
    themeBtn.setAttribute('aria-label', 'Theme: ' + meta.label + ' (click to switch)');
  }

  if (themeBtn) {
    renderThemeButton(currentThemeMode());
    themeBtn.addEventListener('click', function () {
      var cur = currentThemeMode();
      var next = THEME_CYCLE[(THEME_CYCLE.indexOf(cur) + 1) % THEME_CYCLE.length];
      if (next === 'auto') {
        document.documentElement.removeAttribute('data-theme');
      } else {
        document.documentElement.setAttribute('data-theme', next);
      }
      try {
        if (next === 'auto') localStorage.removeItem('cliptyper-theme');
        else localStorage.setItem('cliptyper-theme', next);
      } catch (e) {}
      renderThemeButton(next);
    });
  }

  /* ── 2. Copy Helper ──────────────────────────────────────── */
  function copyText(text, btn) {
    var done = function () {
      var orig = btn.dataset.origLabel || btn.textContent;
      btn.dataset.origLabel = orig;
      btn.textContent = 'Copied';
      setTimeout(function () { btn.textContent = orig; }, 1500);
    };

    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(done, function () {
        fallbackCopy(text, done);
      });
    } else {
      fallbackCopy(text, done);
    }
  }

  function fallbackCopy(text, onDone) {
    var ta = document.createElement('textarea');
    ta.value = text;
    ta.setAttribute('readonly', '');
    ta.style.position = 'fixed';
    ta.style.opacity = '0';
    document.body.appendChild(ta);
    ta.select();
    try {
      document.execCommand('copy');
      onDone();
    } catch (e) {}
    document.body.removeChild(ta);
  }

  document.querySelectorAll('[data-copy-target]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var target = document.getElementById(btn.getAttribute('data-copy-target'));
      if (target) copyText(target.textContent.trim(), btn);
    });
  });

  /* ── 3. Interactive Console Demo (Baustein 1) ────────────── */
  var demoModeSingle = document.getElementById('mode-single');
  var demoModeCred = document.getElementById('mode-cred');
  var demoClipPreview = document.getElementById('demo-clip-preview');
  var demoLoginText = document.getElementById('demo-login-text');
  var demoLoginCursor = document.getElementById('demo-login-cursor');
  var demoPassText = document.getElementById('demo-pass-text');
  var demoPassCursor = document.getElementById('demo-pass-cursor');
  var demoBanner = document.getElementById('demo-banner');
  var demoCtrlV = document.getElementById('demo-ctrlv');
  var demoTypeBtn = document.getElementById('demo-type');
  var demoAbortBtn = document.getElementById('demo-abort');
  var demoSpeed = document.getElementById('demo-speed');
  var demoOverlayBtn = document.getElementById('demo-overlay-btn');
  var demoOverlayLabel = document.getElementById('demo-overlay-label');
  var demoRing = document.getElementById('demo-ring');

  var RING_CIRC = 94.25;
  var demoState = {
    mode: 'single',
    typing: false,
    timerId: null,
    runId: 0
  };

  var DEMO_PASS = 'K9#mP2@xQ7!vL4$z';
  var DEMO_USER = 'admin';

  function setBanner(kind, text) {
    if (!demoBanner) return;
    demoBanner.className = 'console-banner ' + kind;
    demoBanner.textContent = text;
  }

  function setOverlayLabel(text) {
    if (demoOverlayLabel) demoOverlayLabel.textContent = text;
  }

  function setRingProgress(ratio) {
    if (!demoRing) return;
    var clamped = Math.max(0, Math.min(1, ratio));
    demoRing.style.strokeDashoffset = String(RING_CIRC * (1 - clamped));
  }

  function resetConsoleFields() {
    if (demoState.mode === 'single') {
      demoLoginText.textContent = 'root';
      demoLoginCursor.hidden = true;
      demoPassText.textContent = '';
      demoPassCursor.hidden = false;
      demoClipPreview.textContent = DEMO_PASS;
    } else {
      demoLoginText.textContent = '';
      demoLoginCursor.hidden = false;
      demoPassText.textContent = '';
      demoPassCursor.hidden = true;
      demoClipPreview.textContent = DEMO_USER + ' <Tab> ' + DEMO_PASS;
    }
    setRingProgress(0);
    setOverlayLabel('Type');
    demoOverlayBtn.classList.remove('is-active', 'is-done');
  }

  function stopTyping(reasonBanner, kind, isDone) {
    demoState.runId += 1;
    if (demoState.timerId) {
      clearTimeout(demoState.timerId);
      demoState.timerId = null;
    }
    demoState.typing = false;
    demoTypeBtn.disabled = false;
    demoCtrlV.disabled = false;
    demoAbortBtn.disabled = true;
    demoOverlayBtn.classList.remove('is-active');
    setOverlayLabel(isDone ? 'Done' : 'Type');
    if (reasonBanner) setBanner(kind || 'idle', reasonBanner);
  }

  function startTyping() {
    if (demoState.typing) return;

    resetConsoleFields();
    var myRun = ++demoState.runId;
    demoState.typing = true;
    demoTypeBtn.disabled = true;
    demoCtrlV.disabled = true;
    demoAbortBtn.disabled = false;
    demoOverlayBtn.classList.add('is-active');
    demoOverlayBtn.classList.remove('is-done');
    setOverlayLabel('Stop');

    var steps = [];
    if (demoState.mode === 'single') {
      Array.from(DEMO_PASS).forEach(function (ch) {
        steps.push({ stage: 'pass', ch: ch });
      });
    } else {
      Array.from(DEMO_USER).forEach(function (ch) {
        steps.push({ stage: 'user', ch: ch });
      });
      steps.push({ stage: 'tab', pauseMs: 200 });
      Array.from(DEMO_PASS).forEach(function (ch) {
        steps.push({ stage: 'pass', ch: ch });
      });
    }

    var total = steps.length;

    if (prefersReducedMotion()) {
      if (demoState.mode === 'cred') demoLoginText.textContent = DEMO_USER;
      demoLoginCursor.hidden = true;
      demoPassText.textContent = DEMO_PASS;
      demoPassCursor.hidden = false;
      setRingProgress(1);
      demoOverlayBtn.classList.add('is-done');
      stopTyping('Done — typed ' + total + ' keystrokes (reduced motion).', 'done', true);
      return;
    }

    var idx = 0;
    function tick() {
      if (!demoState.typing || demoState.runId !== myRun) return;
      if (idx >= total) {
        setRingProgress(1);
        demoOverlayBtn.classList.add('is-done');
        stopTyping(
          demoState.mode === 'cred'
            ? 'Done — 2-stage login typed.'
            : 'Done — ' + DEMO_PASS.length + ' keystrokes typed.',
          'done',
          true
        );
        return;
      }

      var delay = parseInt(demoSpeed.value, 10) || 45;
      var step = steps[idx++];
      if (step.stage === 'user') {
        demoLoginText.textContent += step.ch;
        setBanner('typing', 'Stage 1/2: typing username (' + idx + '/' + total + ')…');
      } else if (step.stage === 'tab') {
        demoLoginCursor.hidden = true;
        demoPassCursor.hidden = false;
        setBanner('typing', 'Focus verified → sending Tab → pausing 200 ms…');
      } else {
        demoPassText.textContent += step.ch;
        setBanner('typing', 'Typing keystrokes (' + idx + '/' + total + ' · ' + delay + ' ms)… Press Esc to abort.');
      }

      setRingProgress(idx / total);
      demoState.timerId = setTimeout(tick, step.pauseMs || delay);
    }

    tick();
  }

  function onOverlayClick() {
    if (demoState.typing) {
      stopTyping('Stopped from overlay — partial text kept.', 'blocked', false);
    } else {
      startTyping();
    }
  }

  if (demoCtrlV && demoTypeBtn && demoAbortBtn && demoOverlayBtn) {
    demoModeSingle.addEventListener('click', function () {
      if (demoState.typing) stopTyping(null, null, false);
      demoState.mode = 'single';
      demoModeSingle.setAttribute('aria-pressed', 'true');
      demoModeCred.setAttribute('aria-pressed', 'false');
      resetConsoleFields();
      setBanner('idle', 'Ready — try Ctrl+V or trigger ClipTyper.');
    });

    demoModeCred.addEventListener('click', function () {
      if (demoState.typing) stopTyping(null, null, false);
      demoState.mode = 'cred';
      demoModeSingle.setAttribute('aria-pressed', 'false');
      demoModeCred.setAttribute('aria-pressed', 'true');
      resetConsoleFields();
      setBanner('idle', '2-stage mode ready — will type username, Tab, then password.');
    });

    demoCtrlV.addEventListener('click', function () {
      if (demoState.typing) return;
      setBanner('blocked', 'Paste ignored — console accepts keystrokes only (Ctrl+V blocked).');
    });

    demoTypeBtn.addEventListener('click', startTyping);
    demoOverlayBtn.addEventListener('click', onOverlayClick);

    demoAbortBtn.addEventListener('click', function () {
      if (demoState.typing) stopTyping('Typing aborted by Esc — focus protected.', 'blocked', false);
    });

    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && demoState.typing) {
        stopTyping('Typing aborted by Esc — focus protected.', 'blocked', false);
      }
    });
  }

  /* ── 4. Settings Finder (Baustein 2) ─────────────────────── */
  var ENV_PROFILES = {
    vsphere: {
      title: 'VMware vSphere / VMRC',
      why: 'Why paste fails: Console has no clipboard channel.',
      delayLabel: '30–45 ms (35 ms)',
      delayMs: 35,
      method: 'Unicode or VK mode',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Use VK mode when targeting VMRC or when server layout differs.'
    },
    proxmox: {
      title: 'Proxmox VE noVNC / SPICE',
      why: 'Why paste fails: Browser console is not the OS clipboard.',
      delayLabel: '30–45 ms (35 ms)',
      delayMs: 35,
      method: 'Characters (Unicode)',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Raise delay toward 45 ms on high-latency browser connections.'
    },
    hyperv: {
      title: 'Hyper-V VM Connection',
      why: 'Why paste fails: Limited clipboard bridging.',
      delayLabel: '25–40 ms (30 ms)',
      delayMs: 30,
      method: 'Characters (Unicode)',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Works smoothly with Ctrl+Alt+V in windowed mode.'
    },
    ilo: {
      title: 'Dell iDRAC / HPE iLO / IPMI HTML5',
      why: 'Why paste fails: Canvas console accepts keystrokes only.',
      delayLabel: '40–60 ms (50 ms)',
      delayMs: 50,
      method: 'Key presses (VK)',
      vk: true,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Match TargetKeyboardLayout to the server console layout.'
    },
    kvm: {
      title: 'KVM-over-IP (Raritan and similar)',
      why: 'Why paste fails: No clipboard pipe into the session.',
      delayLabel: '45–60 ms (50 ms)',
      delayMs: 50,
      method: 'Key presses (VK)',
      vk: true,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: true,
      credMode: 0,
      credClear: false,
      note: 'Increase delay if the KVM viewer lags; use Overlay in fullscreen.'
    },
    rdp: {
      title: 'RDP / Citrix / Horizon (no shared clipboard)',
      why: 'Why paste fails: Clipboard redirection is not available in the session.',
      delayLabel: '25 ms (RDP) · 35–50 ms (Citrix/Horizon)',
      delayMs: 25,
      method: 'Unicode or VK',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Use Hotkey in windowed mode, Floating Overlay in fullscreen.'
    },
    serial: {
      title: 'AWS EC2 / Azure Serial Console',
      why: 'Why paste fails: Raw TTY stream.',
      delayLabel: '~30 ms (30 ms)',
      delayMs: 30,
      method: 'Characters (Unicode)',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Keep delay around 30 ms so serial buffers do not drop characters.'
    },
    teams: {
      title: 'MS Teams / Zoom Remote Control',
      why: 'Why paste fails: Viewer clipboard is not bridged.',
      delayLabel: '30 ms',
      delayMs: 30,
      method: 'VK Compatibility Mode',
      vk: true,
      newlineLabel: 'Shift+Enter (for chat)',
      newlineCode: 1,
      overlayDefault: false,
      credMode: 0,
      credClear: false,
      note: 'Shift+Enter prevents submitting chat messages mid-snippet.'
    },
    web: {
      title: 'Web forms that block paste',
      why: 'Why paste fails: The page ignores paste events.',
      delayLabel: '25 ms',
      delayMs: 25,
      method: 'Characters (Unicode)',
      vk: false,
      newlineLabel: 'Enter',
      newlineCode: 0,
      overlayDefault: false,
      credMode: 1,
      credClear: true,
      note: 'Credential Auto-Type types user<Tab>password and can clear the clipboard after.'
    }
  };

  var envChips = document.querySelectorAll('.env-chip');
  var diffLayoutCheck = document.getElementById('finder-diff-layout');
  var fullscreenCheck = document.getElementById('finder-fullscreen');
  var finderState = { env: 'ilo' };

  function updateFinder() {
    var p = ENV_PROFILES[finderState.env];
    if (!p) return;

    var diffLayout = diffLayoutCheck && diffLayoutCheck.checked;
    var fullscreen = fullscreenCheck && fullscreenCheck.checked;
    var useVk = p.vk || diffLayout;
    var useOverlay = p.overlayDefault || fullscreen;
    var targetKlid = diffLayout ? '00000409' : '';

    document.getElementById('finder-title').textContent = p.title;
    document.getElementById('finder-why').textContent = p.why;
    document.getElementById('rec-method').textContent = useVk ? 'Key presses (VK)' : p.method;
    document.getElementById('rec-delay').textContent = p.delayLabel;
    document.getElementById('rec-layout').textContent = diffLayout
      ? 'Server layout (e.g. English US · 00000409)'
      : 'Same as this PC ("")';
    document.getElementById('rec-trigger').textContent =
      p.newlineLabel + ' · ' + (useOverlay ? 'Floating Overlay (Ctrl+Shift+H)' : 'Hotkey Ctrl+Alt+V');

    var pathParts = ['Settings → Typing: Delay ' + p.delayMs + ' ms'];
    if (p.newlineCode === 1) pathParts[0] += ', Line breaks: Shift + Enter';
    if (useVk) {
      pathParts.push('Settings → Keyboard: Key presses (VK Compatibility Mode)' +
        (diffLayout ? ' + Target layout (or Tray/Overlay right-click → Keyboard layout)' : ''));
    } else {
      pathParts.push('Settings → Keyboard: Characters (Unicode)');
    }
    if (useOverlay) {
      pathParts.push('Settings → Overlay: Show the overlay button (or press Ctrl+Shift+H)');
    }
    if (p.credMode > 0) {
      pathParts.push('Settings → Credentials: Mode = AutoDetect + Clear the clipboard after');
    }
    document.getElementById('finder-path').textContent = pathParts.join(' · ') + '. ' + p.note;

    var jsonObj = {
      KeystrokeDelayMs: p.delayMs,
      EnableVkCompatibilityMode: useVk,
      TargetKeyboardLayout: targetKlid,
      NewlineHandling: p.newlineCode,
      OverlayEnabled: useOverlay
    };
    if (p.credMode > 0) {
      jsonObj.CredentialAutoTypeMode = p.credMode;
      jsonObj.CredentialAutoClearClipboard = p.credClear;
    }
    document.getElementById('finder-json').textContent = JSON.stringify(jsonObj, null, 2);
  }

  if (envChips.length) {
    envChips.forEach(function (chip) {
      chip.addEventListener('click', function () {
        finderState.env = chip.getAttribute('data-env');
        envChips.forEach(function (c) {
          c.setAttribute('aria-pressed', String(c === chip));
        });
        updateFinder();
      });
    });
    if (diffLayoutCheck) diffLayoutCheck.addEventListener('change', updateFinder);
    if (fullscreenCheck) fullscreenCheck.addEventListener('change', updateFinder);
    updateFinder();
  }

  /* ── 5. Keyboard Layout Check (Baustein 3) ───────────────── */
  /* Simulated key-position tables for the 5 layouts matching KeyboardLayout.cs KLIDs.
     Each key entry maps physical scancode position -> [unshifted, shifted, altGr] + optional dead flags. */
  var LAYOUT_DEFS = (function () {
    var baseLetters = {
      KeyA: ['a', 'A'], KeyB: ['b', 'B'], KeyC: ['c', 'C'], KeyD: ['d', 'D'],
      KeyE: ['e', 'E'], KeyF: ['f', 'F'], KeyG: ['g', 'G'], KeyH: ['h', 'H'],
      KeyI: ['i', 'I'], KeyJ: ['j', 'J'], KeyK: ['k', 'K'], KeyL: ['l', 'L'],
      KeyM: ['m', 'M'], KeyN: ['n', 'N'], KeyO: ['o', 'O'], KeyP: ['p', 'P'],
      KeyQ: ['q', 'Q'], KeyR: ['r', 'R'], KeyS: ['s', 'S'], KeyT: ['t', 'T'],
      KeyU: ['u', 'U'], KeyV: ['v', 'V'], KeyW: ['w', 'W'], KeyX: ['x', 'X'],
      KeyY: ['y', 'Y'], KeyZ: ['z', 'Z'],
      Space: [' ', ' '], Tab: ['\t', '\t']
    };

    function makeLayout(name, overrides) {
      var keys = {};
      Object.keys(baseLetters).forEach(function (k) {
        keys[k] = { n: baseLetters[k][0], s: baseLetters[k][1] };
      });
      Object.keys(overrides).forEach(function (k) {
        keys[k] = overrides[k];
      });
      var charMap = {};
      Object.keys(keys).forEach(function (code) {
        var k = keys[code];
        var slots = [
          { ch: k.n, shift: false, altGr: false, dead: !!k.deadN },
          { ch: k.s, shift: true, altGr: false, dead: !!k.deadS },
          { ch: k.ag, shift: false, altGr: true, dead: !!k.deadAg }
        ];
        slots.forEach(function (slot) {
          if (!slot.ch) return;
          // Prefer non-dead mapping if a non-dead one exists for the same char (e.g. FR-FR '^' on AltGr+9)
          if (!charMap[slot.ch] || (charMap[slot.ch].dead && !slot.dead)) {
            charMap[slot.ch] = {
              code: code,
              shift: slot.shift,
              altGr: slot.altGr,
              dead: slot.dead
            };
          }
        });
      });
      return { name: name, keys: keys, charMap: charMap };
    }

    return {
      '00000409': makeLayout('English (United States)', {
        Backquote: { n: '`', s: '~' },
        Digit1: { n: '1', s: '!' }, Digit2: { n: '2', s: '@' }, Digit3: { n: '3', s: '#' },
        Digit4: { n: '4', s: '$' }, Digit5: { n: '5', s: '%' }, Digit6: { n: '6', s: '^' },
        Digit7: { n: '7', s: '&' }, Digit8: { n: '8', s: '*' }, Digit9: { n: '9', s: '(' },
        Digit0: { n: '0', s: ')' }, Minus: { n: '-', s: '_' }, Equal: { n: '=', s: '+' },
        BracketLeft: { n: '[', s: '{' }, BracketRight: { n: ']', s: '}' }, Backslash: { n: '\\', s: '|' },
        Semicolon: { n: ';', s: ':' }, Quote: { n: "'", s: '"' },
        Comma: { n: ',', s: '<' }, Period: { n: '.', s: '>' }, Slash: { n: '/', s: '?' }
      }),
      '00000809': makeLayout('English (United Kingdom)', {
        Backquote: { n: '`', s: '¬', ag: '¦' },
        Digit1: { n: '1', s: '!' }, Digit2: { n: '2', s: '"' }, Digit3: { n: '3', s: '£' },
        Digit4: { n: '4', s: '$', ag: '€' }, Digit5: { n: '5', s: '%' }, Digit6: { n: '6', s: '^' },
        Digit7: { n: '7', s: '&' }, Digit8: { n: '8', s: '*' }, Digit9: { n: '9', s: '(' },
        Digit0: { n: '0', s: ')' }, Minus: { n: '-', s: '_' }, Equal: { n: '=', s: '+' },
        BracketLeft: { n: '[', s: '{' }, BracketRight: { n: ']', s: '}' }, Backslash: { n: '#', s: '~' },
        Semicolon: { n: ';', s: ':' }, Quote: { n: "'", s: '@' },
        IntlBackslash: { n: '\\', s: '|' },
        Comma: { n: ',', s: '<' }, Period: { n: '.', s: '>' }, Slash: { n: '/', s: '?' }
      }),
      '00000407': makeLayout('German (Germany)', {
        KeyY: { n: 'z', s: 'Z' }, KeyZ: { n: 'y', s: 'Y' },
        KeyQ: { n: 'q', s: 'Q', ag: '@' }, KeyE: { n: 'e', s: 'E', ag: '€' }, KeyM: { n: 'm', s: 'M', ag: 'µ' },
        Backquote: { n: '^', s: '°', deadN: true },
        Digit1: { n: '1', s: '!' }, Digit2: { n: '2', s: '"', ag: '²' }, Digit3: { n: '3', s: '§', ag: '³' },
        Digit4: { n: '4', s: '$' }, Digit5: { n: '5', s: '%' }, Digit6: { n: '6', s: '&' },
        Digit7: { n: '7', s: '/', ag: '{' }, Digit8: { n: '8', s: '(', ag: '[' },
        Digit9: { n: '9', s: ')', ag: ']' }, Digit0: { n: '0', s: '=', ag: '}' },
        Minus: { n: 'ß', s: '?', ag: '\\' }, Equal: { n: '´', s: '`', deadN: true, deadS: true },
        BracketLeft: { n: 'ü', s: 'Ü' }, BracketRight: { n: '+', s: '*', ag: '~' },
        Semicolon: { n: 'ö', s: 'Ö' }, Quote: { n: 'ä', s: 'Ä' }, Backslash: { n: '#', s: "'" },
        IntlBackslash: { n: '<', s: '>', ag: '|' },
        Comma: { n: ',', s: ';' }, Period: { n: '.', s: ':' }, Slash: { n: '-', s: '_' }
      }),
      '00000807': makeLayout('German (Switzerland)', {
        KeyY: { n: 'z', s: 'Z' }, KeyZ: { n: 'y', s: 'Y' },
        KeyE: { n: 'e', s: 'E', ag: '€' },
        Backquote: { n: '§', s: '°' },
        Digit1: { n: '1', s: '+', ag: '¦' }, Digit2: { n: '2', s: '"', ag: '@' },
        Digit3: { n: '3', s: '*', ag: '#' }, Digit4: { n: '4', s: 'ç' },
        Digit5: { n: '5', s: '%' }, Digit6: { n: '6', s: '&', ag: '¬' },
        Digit7: { n: '7', s: '/', ag: '|' }, Digit8: { n: '8', s: '(', ag: '¢' },
        Digit9: { n: '9', s: ')' }, Digit0: { n: '0', s: '=' },
        Minus: { n: "'", s: '?', ag: '´', deadAg: true },
        Equal: { n: '^', s: '`', ag: '~', deadN: true, deadS: true, deadAg: true },
        BracketLeft: { n: 'ü', s: 'è', ag: '[' }, BracketRight: { n: '¨', s: '!', ag: ']', deadN: true },
        Semicolon: { n: 'ö', s: 'é' }, Quote: { n: 'ä', s: 'à', ag: '{' }, Backslash: { n: '$', s: '£', ag: '}' },
        IntlBackslash: { n: '<', s: '>', ag: '\\' },
        Comma: { n: ',', s: ';' }, Period: { n: '.', s: ':' }, Slash: { n: '-', s: '_' }
      }),
      '0000040C': makeLayout('French (France)', {
        KeyQ: { n: 'a', s: 'A' }, KeyW: { n: 'z', s: 'Z' },
        KeyA: { n: 'q', s: 'Q' }, KeyZ: { n: 'w', s: 'W' },
        Semicolon: { n: 'm', s: 'M' }, KeyM: { n: ',', s: '?' },
        KeyE: { n: 'e', s: 'E', ag: '€' },
        Backquote: { n: '²' },
        Digit1: { n: '&', s: '1' }, Digit2: { n: 'é', s: '2', ag: '~', deadAg: true },
        Digit3: { n: '"', s: '3', ag: '#' }, Digit4: { n: "'", s: '4', ag: '{' },
        Digit5: { n: '(', s: '5', ag: '[' }, Digit6: { n: '-', s: '6', ag: '|' },
        Digit7: { n: 'è', s: '7', ag: '`', deadAg: true }, Digit8: { n: '_', s: '8', ag: '\\' },
        Digit9: { n: 'ç', s: '9', ag: '^' }, Digit0: { n: 'à', s: '0', ag: '@' },
        Minus: { n: ')', s: '°', ag: ']' }, Equal: { n: '=', s: '+', ag: '}' },
        BracketLeft: { n: '^', s: '¨', deadN: true, deadS: true },
        BracketRight: { n: '$', s: '£', ag: '¤' },
        Quote: { n: 'ù', s: '%' }, Backslash: { n: '*', s: 'µ' },
        IntlBackslash: { n: '<', s: '>' },
        Comma: { n: ';', s: '.' }, Period: { n: ':', s: '/' }, Slash: { n: '!', s: '§' }
      })
    };
  })();

  var pcSelect = document.getElementById('pc-layout');
  var targetSelect = document.getElementById('target-layout');
  var swapBtn = document.getElementById('swap-layouts');
  var sampleInput = document.getElementById('layout-sample');
  var rawOutput = document.getElementById('raw-output');
  var rawPill = document.getElementById('raw-pill');
  var vkOutput = document.getElementById('vk-output');
  var vkPill = document.getElementById('vk-pill');
  var vkMods = document.getElementById('vk-mods');
  var unmapOutput = document.getElementById('unmap-output');
  var unmapPill = document.getElementById('unmap-pill');

  function shortKeyName(code) {
    if (code.indexOf('Key') === 0) return code.slice(3);
    if (code.indexOf('Digit') === 0) return code.slice(5);
    var aliases = {
      Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']',
      Backslash: '\\', Semicolon: ';', Quote: "'", Comma: ',',
      Period: '.', Slash: '/', Backquote: '`', IntlBackslash: '<>'
    };
    return aliases[code] || code;
  }

  function makeSpan(text, cls) {
    var s = document.createElement('span');
    if (cls) s.className = cls;
    s.textContent = text;
    return s;
  }

  function evaluateLayouts() {
    if (!pcSelect || !targetSelect || !sampleInput) return;
    var pc = LAYOUT_DEFS[pcSelect.value];
    var target = LAYOUT_DEFS[targetSelect.value];
    if (!pc || !target) return;

    var chars = Array.from(sampleInput.value || '');
    rawOutput.textContent = '';
    vkOutput.textContent = '';
    vkMods.textContent = '';
    unmapOutput.textContent = '';

    if (chars.length === 0) {
      rawOutput.appendChild(makeSpan('(enter sample text above)', 'c-dim'));
      vkOutput.appendChild(makeSpan('(enter sample text above)', 'c-dim'));
      unmapOutput.appendChild(makeSpan('None', 'ch ch-ok'));
      rawPill.textContent = '0 altered';
      vkPill.textContent = '0 / 0 mapped';
      unmapPill.textContent = '0 unmappable';
      return;
    }

    var alteredCount = 0;
    var mappedCount = 0;
    var unmappableDistinct = [];
    var modTags = [];
    var seenModChars = {};

    chars.forEach(function (ch) {
      if (ch === '\r' || ch === '\n') return;

      /* (a) Without target layout: PC key position sent raw to remote layout */
      var srcMap = pc.charMap[ch];
      var received = null;
      if (srcMap && target.keys[srcMap.code]) {
        var tk = target.keys[srcMap.code];
        received = srcMap.altGr ? tk.ag : (srcMap.shift ? tk.s : tk.n);
      }

      if (received === ch) {
        rawOutput.appendChild(document.createTextNode(ch));
      } else {
        alteredCount++;
        rawOutput.appendChild(makeSpan(received || '∅', 'ch ch-mismatch'));
      }

      /* (b) & (c) With ClipTyper VK + Target Layout */
      var dstMap = target.charMap[ch];
      if (dstMap) {
        mappedCount++;
        vkOutput.appendChild(makeSpan(ch, 'ch ch-ok'));
        if ((dstMap.shift || dstMap.altGr || dstMap.dead) && !seenModChars[ch] && modTags.length < 6) {
          var isPlainUpper = /^[A-Z]$/.test(ch) && dstMap.shift && !dstMap.altGr && !dstMap.dead;
          if (!isPlainUpper) {
            seenModChars[ch] = true;
            var parts = [];
            if (dstMap.altGr) parts.push('AltGr');
            if (dstMap.shift) parts.push('Shift');
            parts.push(shortKeyName(dstMap.code));
            if (dstMap.dead) parts.push('+Space');
            modTags.push(ch + ': ' + parts.join('+'));
          }
        }
      } else {
        vkOutput.appendChild(makeSpan(ch, 'ch ch-skip'));
        if (unmappableDistinct.indexOf(ch) === -1) {
          unmappableDistinct.push(ch);
        }
      }
    });

    rawPill.textContent = alteredCount === 0 ? 'All match' : alteredCount + ' altered';
    vkPill.textContent = mappedCount + ' / ' + chars.length + ' mapped';
    unmapPill.textContent = unmappableDistinct.length + ' unmappable';

    if (modTags.length > 0) {
      modTags.forEach(function (tag) {
        vkMods.appendChild(makeSpan(tag, 'mod-tag'));
      });
    } else {
      vkMods.appendChild(makeSpan('Direct keystrokes on target layout', 'mod-tag'));
    }

    if (unmappableDistinct.length === 0) {
      unmapOutput.appendChild(makeSpan('None — all characters can be typed on ' + target.name + '.', 'ch ch-ok'));
    } else {
      unmappableDistinct.forEach(function (ch, i) {
        if (i > 0) unmapOutput.appendChild(document.createTextNode(' '));
        unmapOutput.appendChild(makeSpan(ch, 'ch ch-skip'));
      });
    }
  }

  if (pcSelect && targetSelect && sampleInput) {
    pcSelect.addEventListener('change', evaluateLayouts);
    targetSelect.addEventListener('change', evaluateLayouts);
    sampleInput.addEventListener('input', evaluateLayouts);

    if (swapBtn) {
      swapBtn.addEventListener('click', function () {
        var tmp = pcSelect.value;
        pcSelect.value = targetSelect.value;
        targetSelect.value = tmp;
        evaluateLayouts();
      });
    }

    document.querySelectorAll('.preset-btn').forEach(function (btn) {
      btn.addEventListener('click', function () {
        sampleInput.value = btn.getAttribute('data-preset') || '';
        evaluateLayouts();
      });
    });

    evaluateLayouts();
  }

  /* ── 6. Comparison Scenario Filter (Baustein 4) ──────────── */
  var filterChips = document.querySelectorAll('.filter-chip');
  var cmpRows = document.querySelectorAll('table.cmp tbody tr');

  if (filterChips.length && cmpRows.length) {
    filterChips.forEach(function (chip) {
      chip.addEventListener('click', function () {
        var f = chip.getAttribute('data-filter');
        filterChips.forEach(function (c) {
          c.setAttribute('aria-pressed', String(c === chip));
        });
        cmpRows.forEach(function (row) {
          if (f === 'all') {
            row.classList.remove('is-dimmed', 'is-highlighted');
          } else {
            var tags = (row.getAttribute('data-tags') || '').split(' ');
            var match = tags.indexOf(f) !== -1;
            row.classList.toggle('is-highlighted', match);
            row.classList.toggle('is-dimmed', !match);
          }
        });
      });
    });
  }
})();
