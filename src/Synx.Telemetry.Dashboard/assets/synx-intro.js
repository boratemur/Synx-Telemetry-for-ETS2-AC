// SYNX intro animation — procedural WebGL2 shader background + a fading
// motto/logo overlay. Ported from Synx.Telemetry.OpenScene/{index.html,
// script.js,style.css} into one self-contained mountSynxIntro(container, opts)
// so it can be dropped into an arbitrary container (the dashboard's overlay
// div, or Desktop's data: URL loading screen) instead of owning the whole
// page. Fades use the Web Animations API so no external stylesheet is
// needed — everything the module touches is built and torn down in JS.
//
// Shader: made by Matthias Hurrle (@atzedent).
(function () {
  'use strict';

  var VERTEX_SRC = '#version 300 es\n' +
    '#ifdef GL_FRAGMENT_PRECISION_HIGH\n' +
    'precision highp float;\n' +
    '#else\n' +
    'precision mediump float;\n' +
    '#endif\n' +
    '\n' +
    'in vec2 position;\n' +
    '\n' +
    'void main(void) {\n' +
    '    gl_Position = vec4(position, 0., 1.);\n' +
    '}\n';

  var FRAGMENT_SRC = '#version 300 es\n' +
    '#ifdef GL_FRAGMENT_PRECISION_HIGH\n' +
    'precision highp float;\n' +
    '#else\n' +
    'precision mediump float;\n' +
    '#endif\n' +
    '\n' +
    'out vec4 fragColor;\n' +
    '\n' +
    'uniform vec2 resolution;\n' +
    'uniform vec2 touch;\n' +
    'uniform float time;\n' +
    'uniform int pointerCount;\n' +
    '\n' +
    '#define T (time+12.)\n' +
    '#define S smoothstep\n' +
    '#define P pointerCount\n' +
    '#define mouse (touch/resolution)\n' +
    '#define rot(a) mat2(cos(a),-sin(a),sin(a),cos(a))\n' +
    '#define syl(p,s) (length(p)-s)\n' +
    '\n' +
    'float rnd(vec2 p) {\n' +
    '  return fract(sin(dot(p, vec2(12.233, 78.599)))*45876.53521);\n' +
    '}\n' +
    '\n' +
    'float smin(float a, float b, float k) {\n' +
    '  float h = clamp(.5+.5*(b-a)/k, .0, 1.);\n' +
    '  return mix(b, a, h)-k*h*(1.-h);\n' +
    '}\n' +
    '\n' +
    'float egg(vec3 p, vec3 s) {\n' +
    '  return (length(p / s) - 1.) * min(min(s.x, s.y), s.z);\n' +
    '}\n' +
    '\n' +
    'float box(vec3 p, vec3 s, float r) {\n' +
    '  p = abs(p)-s;\n' +
    '  return length(max(p,.0))+min(.0, max(max(p.x, p.y), p.z))-r;\n' +
    '}\n' +
    '\n' +
    'float dsc(vec3 p, vec2 s, float r) {\n' +
    '  vec2 e = vec2(abs(length(p.xy)), abs(p.z))-s;\n' +
    '  return length(max(e,.0))+min(.0, max(e.x, e.y))-r;\n' +
    '}\n' +
    '\n' +
    'float fin(vec3 p) {\n' +
    '  p.x += exp(-cos(T*.5)*.5)-.25;\n' +
    '  vec3 q = p;\n' +
    '  q.y -= .5;\n' +
    '  q.x += .6;\n' +
    '  float o = dsc(p, vec2(1.2,.0125)*1.2,.0),\n' +
    '  i = dsc(q, vec2(.8,.5)*1.4,.0);\n' +
    '  return max(o, -i*.5);\n' +
    '}\n' +
    '\n' +
    'float mat = .0;\n' +
    'float map(vec3 p) {\n' +
    '  float t = T*2.;\n' +
    '  vec3 q = p+vec3(0, 1.05, 0);\n' +
    '  q.yz += .125*sin(t+q.xz*1.5);\n' +
    '  vec3 st = p+vec3(0, 1.5+.2*sin(-1.+t), 0);\n' +
    '\n' +
    '  float d = 5e5,\n' +
    '  flr = box(q, vec3(9,.05, 9),.05),\n' +
    '  sph = fin(st);\n' +
    '\n' +
    '  d = min(d, flr);\n' +
    '  d = smin(d, -egg(st+vec3(1.85,0,0),vec3(.4,.2,.1)),-.5);\n' +
    '  d = min(d, sph);\n' +
    '\n' +
    '  if (d == sph) mat = 1.;\n' +
    '  else mat = .0;\n' +
    '\n' +
    '  return d;\n' +
    '}\n' +
    '\n' +
    'vec3 norm(vec3 p) {\n' +
    '  vec2 e = vec2(1e-3, 0);\n' +
    '  float d = map(p);\n' +
    '  vec3 n = d-vec3(\n' +
    '    map(p-e.xyy),\n' +
    '    map(p-e.yxy),\n' +
    '    map(p-e.yyx)\n' +
    '  );\n' +
    '  return normalize(n);\n' +
    '}\n' +
    '\n' +
    'float tween(float x) {\n' +
    '  return x*x*x*(10. + x*(-15. + 6.*x));\n' +
    '}\n' +
    '\n' +
    'void cam(inout vec3 p) {\n' +
    '  if (P > 0) {\n' +
    '    p.yz *= rot(-.15);\n' +
    '    p.xz *= rot((.65 - mouse.x) * acos(-1.) * 2.);\n' +
    '  } else {\n' +
    '    p.z -= .05*-sin(T*2.+p.y*1.5);\n' +
    '    p.yz *= rot(-.1);\n' +
    '    p.xz *= rot(.2-.6*sin(T*.6)+tween(.5+.5*sin(T*.2)));\n' +
    '  }\n' +
    '}\n' +
    '\n' +
    'void main(void) {\n' +
    '  vec2 uv = (gl_FragCoord.xy-.5*resolution)/min(resolution.x, resolution.y);\n' +
    '  vec3 col = vec3(0), ro = vec3(0, 0, -4), rd = normalize(vec3(uv, 1));\n' +
    '\n' +
    '  cam(ro);\n' +
    '  cam(rd);\n' +
    '\n' +
    '  vec3 p = ro;\n' +
    '  const float steps = 200., maxd = 20.;\n' +
    '  float i = .0, dd = .0, at = .0;\n' +
    '\n' +
    '  for (; i < steps; i++) {\n' +
    '    float d = map(p)*.5;\n' +
    '    if (d < 1e-3) {\n' +
    '      if (mat == 1.) {\n' +
    '        col = vec3(3, 2, 1)/3.;\n' +
    '        break;\n' +
    '      }\n' +
    '      d = 1e-2;\n' +
    '      vec3 n = norm(p);\n' +
    '      rd = reflect(rd, n);\n' +
    '    }\n' +
    '    if (dd > maxd) {\n' +
    '      dd = maxd;\n' +
    '      break;\n' +
    '    }\n' +
    '    p += rd*d;\n' +
    '    dd += d;\n' +
    '    at += .1*(.1/dd);\n' +
    '  }\n' +
    '\n' +
    '  vec3 tint = vec3(3, 2, 1)*at;\n' +
    '  float glow = S(.2,.6, i/steps*1.5);\n' +
    '  col += rnd(p.xz)*.31;\n' +
    '  col += glow*tint;\n' +
    '  col.yz *= rot((P > 0?.0: .5*tween(sin(T*.2)*.5+.5)-.5));\n' +
    '  col.xz *= rot(2.75);\n' +
    '  col = exp(-col*8.);\n' +
    '  col = sqrt(col);\n' +
    '  col = exp(-col*10.);\n' +
    '  col += uv.x*uv.y*.3;\n' +
    '  col *= S(1.,.0, dot(uv, uv));\n' +
    '\n' +
    '  fragColor = vec4(col, 1);\n' +
    '}\n';

  function h(tag, style) {
    var e = document.createElement(tag);
    if (style) Object.assign(e.style, style);
    return e;
  }

  // container: element to render into. opts:
  //   logoSrc (default 'logo.svg'), motto (default 'detect. connect. drive.'),
  //   loop (default false — run forever, e.g. a loading screen of unknown
  //   length), onComplete (fires once, after the fixed visible duration and
  //   the exit fade, ignored when loop is true).
  function mountSynxIntro(container, opts) {
    opts = opts || {};
    var logoSrc = opts.logoSrc || 'logo.svg';
    var motto = opts.motto || 'detect. connect. drive.';
    var loop = !!opts.loop;
    var onComplete = opts.onComplete;
    var VISIBLE_MS = 4200;
    var FADE_MS = 600;

    if (getComputedStyle(container).position === 'static') container.style.position = 'relative';
    container.style.overflow = 'hidden';

    var stage = h('div', {
      position: 'absolute', inset: '0',
      background: 'repeating-radial-gradient(circle at center, #444 0 10%, #111 10% 20%)',
    });
    container.appendChild(stage);

    var canvas = h('canvas', { position: 'absolute', inset: '0', width: '100%', height: '100%', display: 'block', touchAction: 'none' });
    stage.appendChild(canvas);

    var overlay = h('div', {
      position: 'absolute', inset: '0', display: 'flex', flexDirection: 'column',
      alignItems: 'center', pointerEvents: 'none',
    });
    var mottoEl = h('h1', {
      margin: '8vh 0 0', color: 'rgba(102,255,0,0.9)', fontSize: '2.5rem', letterSpacing: '8px',
      textTransform: 'uppercase', fontWeight: '300', textShadow: '0 0 20px rgba(255,255,255,0.5)',
      fontFamily: '"Segoe UI",Tahoma,Geneva,Verdana,sans-serif', opacity: '0',
    });
    mottoEl.textContent = motto;
    var logoWrap = h('div', { marginTop: '5vh', display: 'flex', flexDirection: 'column', alignItems: 'center', opacity: '0' });
    var logoImg = h('img', { width: '150px', height: 'auto', filter: 'drop-shadow(0 10px 15px rgba(0,0,0,0.5))' });
    logoImg.src = logoSrc;
    logoImg.alt = 'Logo';
    logoWrap.appendChild(logoImg);
    overlay.appendChild(mottoEl);
    overlay.appendChild(logoWrap);
    stage.appendChild(overlay);

    var fadeUp = function (el, delayMs, durMs) {
      el.animate(
        [{ opacity: 0, transform: 'translateY(-20px)' }, { opacity: 1, transform: 'translateY(0)' }],
        { duration: durMs, delay: delayMs, easing: 'ease-in-out', fill: 'forwards' }
      );
    };
    fadeUp(mottoEl, 0, 900);
    fadeUp(logoWrap, 300, 1100);

    // ── WebGL2 shader loop ────────────────────────────────────────────────
    var gl = canvas.getContext('webgl2');
    // GPU yuku dusurmek icin (raymarched shader, piksel basina pahalidir) hem taban
    // carpan hem de ust sinir dusuruldu - onceki 0.5*dpr (ust sinirsiz) yuksek-DPI
    // ekranlarda tam cozunurluge kadar cikip bazi sistemlerde ses cizirtisina/kasmaya
    // yol aciyordu.
    var dpr = Math.min(0.6, Math.max(0.35, 0.35 * (window.devicePixelRatio || 1)));
    var touches = new Map();
    var touching = false;
    var program = null, buffer = null, vertices = [];
    var uTime, uTouch, uResolution, uPointerCount;
    var rafId = null;
    var stopped = false;
    var ro = null;

    function compile(shader, source) {
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(shader));
    }
    function setup() {
      var vs = gl.createShader(gl.VERTEX_SHADER);
      var fs = gl.createShader(gl.FRAGMENT_SHADER);
      program = gl.createProgram();
      compile(vs, VERTEX_SRC);
      compile(fs, FRAGMENT_SRC);
      gl.attachShader(program, vs);
      gl.attachShader(program, fs);
      gl.linkProgram(program);
      if (!gl.getProgramParameter(program, gl.LINK_STATUS)) console.error(gl.getProgramInfoLog(program));

      vertices = [-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1];
      buffer = gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
      gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(vertices), gl.STATIC_DRAW);

      var position = gl.getAttribLocation(program, 'position');
      gl.enableVertexAttribArray(position);
      gl.vertexAttribPointer(position, 2, gl.FLOAT, false, 0, 0);

      uTime = gl.getUniformLocation(program, 'time');
      uTouch = gl.getUniformLocation(program, 'touch');
      uPointerCount = gl.getUniformLocation(program, 'pointerCount');
      uResolution = gl.getUniformLocation(program, 'resolution');
    }
    function resize() {
      var w = container.clientWidth || window.innerWidth;
      var hpx = container.clientHeight || window.innerHeight;
      canvas.width = w * dpr;
      canvas.height = hpx * dpr;
      gl.viewport(0, 0, canvas.width, canvas.height);
    }
    function getTouchXY() {
      if (!touches.size) return [0, 0];
      for (var entry of touches) {
        var t = entry[1];
        return [dpr * t.clientX, dpr * (canvas.clientHeight - t.clientY)];
      }
      return [0, 0];
    }
    function draw(now) {
      gl.clearColor(0, 0, 0, 1);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.useProgram(program);
      gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
      gl.uniform1f(uTime, now * 0.001);
      var txy = getTouchXY();
      gl.uniform2f(uTouch, txy[0], txy[1]);
      gl.uniform1i(uPointerCount, touches.size);
      gl.uniform2f(uResolution, canvas.width, canvas.height);
      gl.drawArrays(gl.TRIANGLES, 0, vertices.length * 0.5);
    }
    function frame(now) {
      if (stopped) return;
      draw(now);
      rafId = requestAnimationFrame(frame);
    }

    var onPointerDown = function (e) { touching = true; touches.set(e.pointerId, e); };
    var onPointerMove = function (e) { if (!touching) return; touches.set(e.pointerId, e); };
    var onPointerUp = function () { touching = false; touches.clear(); };

    if (gl) {
      setup();
      resize();
      rafId = requestAnimationFrame(frame);
      canvas.addEventListener('pointerdown', onPointerDown);
      canvas.addEventListener('pointermove', onPointerMove);
      canvas.addEventListener('pointerup', onPointerUp);
      canvas.addEventListener('pointerout', onPointerUp);
      ro = (typeof ResizeObserver !== 'undefined') ? new ResizeObserver(resize) : null;
      if (ro) ro.observe(container);
      window.addEventListener('resize', resize);
    } else {
      console.warn('synx-intro: WebGL2 not supported here, showing the static background only');
    }

    var dismissTimer = null;
    function dismiss() {
      stage.style.transition = 'opacity ' + FADE_MS + 'ms ease';
      stage.style.opacity = '0';
      setTimeout(function () {
        api.stop();
        if (typeof onComplete === 'function') onComplete();
      }, FADE_MS);
    }
    if (!loop) dismissTimer = setTimeout(dismiss, VISIBLE_MS);

    var api = {
      stop: function () {
        if (stopped) return;
        stopped = true;
        if (rafId) cancelAnimationFrame(rafId);
        if (dismissTimer) clearTimeout(dismissTimer);
        if (ro) ro.disconnect();
        window.removeEventListener('resize', resize);
        canvas.removeEventListener('pointerdown', onPointerDown);
        canvas.removeEventListener('pointermove', onPointerMove);
        canvas.removeEventListener('pointerup', onPointerUp);
        canvas.removeEventListener('pointerout', onPointerUp);
        if (stage.parentNode === container) container.removeChild(stage);
      },
    };
    return api;
  }

  window.mountSynxIntro = mountSynxIntro;
})();
