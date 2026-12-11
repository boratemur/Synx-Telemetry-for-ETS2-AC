// Synx Telemetry - Masaustu Sarmalayici (Electron)
//
// Bu dosya Synx.Telemetry.Dashboard'un HTML/JS/CSS'ini HICBIR SEKILDE degistirmez.
// Tek gorevi: Synx.Telemetry.Backend.exe'yi (bulabilirse) arka planda baslatmak ve
// zaten TEK portta (8181) servis ettigi dashboard'u yerel bir tarayici penceresi
// yerine bagimsiz bir masaustu penceresinde acmak.
//
// Akis:
//   1) Backend zaten calisiyor mu diye kontrol et (http://localhost:8181).
//   2) Calismiyorsa, bilinen derleme ciktilarindan birini bul ve baslat.
//   3) Backend hazir olana kadar bir "yukleniyor" ekrani goster.
//   4) Hazir olunca pencereyi dogrudan http://localhost:8181 adresine yonlendir.
'use strict';

const { app, BrowserWindow, Menu, shell, ipcMain } = require('electron');
const { spawn } = require('child_process');
const http = require('http');
const os = require('os');
const path = require('path');
const fs = require('fs');
const QRCode = require('qrcode');

const PORT = 8181;
const DASHBOARD_URL = `http://localhost:${PORT}`;
const BACKEND_DIR = path.join(__dirname, '..', 'Synx.Telemetry.Backend');
const DASHBOARD_DIR = path.join(__dirname, '..', 'Synx.Telemetry.Dashboard');

// Yukleniyor ekraninda oynatilan SYNX intro animasyonu - dashboard'un kendi
// assets/synx-intro.js'inden OKUNUR (tek kaynak - dashboard dosyalari hala
// hicbir sekilde DEGISTIRILMEZ), backend hazir olana kadar loop:true ile
// donuk bir spinner yerine gosterilir. Bu ekran data: URL'de yasadigi icin
// dashboard'un servis ettigi goreli "logo.svg"ye erisemez - o yuzden logo da
// ayni sekilde diskten okunup data: URI'ye cevrilip inline ediliyor. Ikisinden
// biri bulunamazsa (ör. bagimsiz bir kopya/eksik dosya) eski basit spinner'a
// sessizce geri duser.
let introScriptCache = null;
function getIntroScript() {
  if (introScriptCache === null) {
    try {
      introScriptCache = fs.readFileSync(path.join(DASHBOARD_DIR, 'assets', 'synx-intro.js'), 'utf8');
    } catch {
      introScriptCache = '';
    }
  }
  return introScriptCache;
}

let introLogoDataUrlCache = null;
function getIntroLogoDataUrl() {
  if (introLogoDataUrlCache === null) {
    try {
      const svg = fs.readFileSync(path.join(DASHBOARD_DIR, 'assets', 'logo.svg'));
      introLogoDataUrlCache = `data:image/svg+xml;base64,${svg.toString('base64')}`;
    } catch {
      introLogoDataUrlCache = '';
    }
  }
  return introLogoDataUrlCache;
}

// Oncelik sirasi: KURULU/PAKETLENMIS uygulamanin kendi bundle'i (extraResources -
// bkz. package.json) > tek-dosya Native AOT publish ciktisi > Release derlemesi >
// Debug derlemesi. SelfContained=true oldugu icin bu exe'lerin hicbiri "dotnet"
// host'una ihtiyac duymaz, hepsi bagimsiz calisir (bkz. Synx.Telemetry.Backend.csproj).
// process.resourcesPath, hem paketlenmis app'te (resources/) hem "npm start" ile
// gelistirme modunda (electron'un kendi resources klasoru) tanimlidir - gelistirme
// modunda bizim backend/ alt klasorumuz orada bulunmayacagi icin fs.existsSync bu
// adayi sessizce atlar, ilk gercek eslesmeye duser.
const BACKEND_TFM = 'net8.0-windows10.0.19041.0';
const BACKEND_EXE_CANDIDATES = [
  path.join(process.resourcesPath, 'backend', 'Synx.Telemetry.Backend.exe'),
  path.join(BACKEND_DIR, 'bin', 'Release', BACKEND_TFM, 'win-x64', 'publish', 'Synx.Telemetry.Backend.exe'),
  path.join(BACKEND_DIR, 'bin', 'Release', BACKEND_TFM, 'win-x64', 'Synx.Telemetry.Backend.exe'),
  path.join(BACKEND_DIR, 'bin', 'Debug', BACKEND_TFM, 'win-x64', 'Synx.Telemetry.Backend.exe'),
];

let mainWindow = null;
/** @type {import('child_process').ChildProcess | null} */
let backendProcess = null;
let backendStartedByUs = false;

/** @type {BrowserWindow | null} */
let connectWindow = null;
let connectStatusTimer = null;

/** @type {BrowserWindow | null} */
let helpWindow = null;

// Ana penceredeki bindirme butonu (connect-overlay-preload.js) icin bagli
// cihaz sayisini periyodik olarak yayinlayan zamanlayici.
let mainStatusTimer = null;

if (!app.requestSingleInstanceLock()) {
  // Uygulama zaten acik: ikinci kopyayi kapat, mevcut pencereyi one getir.
  app.quit();
} else {
  app.on('second-instance', () => {
    if (mainWindow) {
      if (mainWindow.isMinimized()) mainWindow.restore();
      mainWindow.focus();
    }
  });

  app.whenReady().then(main);
}

async function main() {
  buildMenu();
  createWindow();
  await ensureBackendRunning();
}

function createWindow() {
  mainWindow = new BrowserWindow({
    width: 1440,
    height: 900,
    minWidth: 1024,
    minHeight: 640,
    backgroundColor: '#0a0a0a',
    title: 'Synx Telemetry',
    icon: path.join(__dirname, 'build', 'icon.ico'),
    autoHideMenuBar: true,
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      preload: path.join(__dirname, 'connect-overlay-preload.js'),
    },
  });

  // Dashboard disina cikan linkler (varsa) sistem tarayicisinda acilsin, pencere icinde degil.
  mainWindow.webContents.setWindowOpenHandler(({ url }) => {
    if (!url.startsWith(DASHBOARD_URL)) {
      // Yalnizca web baglantilari: file:, smb: ya da ozel protokol semalari acilmaz.
      let protocol = '';
      try { protocol = new URL(url).protocol; } catch { /* gecersiz URL */ }
      if (protocol === 'http:' || protocol === 'https:') {
        shell.openExternal(url);
      }
      return { action: 'deny' };
    }
    return { action: 'allow' };
  });

  mainWindow.loadURL(loadingScreenUrl('Synx Telemetry baslatiliyor...'));

  mainWindow.on('closed', () => {
    mainWindow = null;
    if (mainStatusTimer) {
      clearInterval(mainStatusTimer);
      mainStatusTimer = null;
    }
  });
}

async function ensureBackendRunning() {
  const alreadyUp = await pingBackend();
  if (alreadyUp) {
    await waitForBackendAndLoad();
    return;
  }

  const exePath = BACKEND_EXE_CANDIDATES.find((p) => fs.existsSync(p));
  if (!exePath) {
    showError(
      'Backend derlemesi bulunamadi',
      [
        'Asagidaki klasorlerin hicbirinde Synx.Telemetry.Backend.exe bulunamadi:',
        ...BACKEND_EXE_CANDIDATES.map((p) => `  - ${p}`),
        '',
        'Once backend projesini derleyin, ornegin:',
        '  cd "Synx.Telemetry.Backend"',
        '  dotnet build -c Release',
      ].join('\n')
    );
    return;
  }

  try {
    backendProcess = spawn(exePath, [], {
      cwd: path.dirname(exePath),
      stdio: 'ignore',
      windowsHide: true,
    });
    backendStartedByUs = true;

    backendProcess.on('error', (err) => {
      showError('Backend baslatilamadi', String(err));
    });

    backendProcess.on('exit', (code) => {
      // Beklenmedik erken cikis (ör. 8181 portu zaten baskasi tarafindan kullaniliyor,
      // ya da "netsh http add urlacl" hic calistirilmamis - bkz. Backend README).
      if (backendStartedByUs && mainWindow && !mainWindow.webContents.getURL().startsWith(DASHBOARD_URL)) {
        showError(
          'Backend beklenmedik sekilde kapandi',
          [
            `Cikis kodu: ${code}`,
            '',
            'Olasi nedenler:',
            '  - 8181 portu baska bir Synx Telemetry kopyasi tarafindan kullaniliyor.',
            '  - "netsh http add urlacl url=http://+:8181/ user=Everyone" hic calistirilmadi',
            '    (bkz. Backend README) ve uygulama Yonetici olarak baslatilmadi.',
          ].join('\n')
        );
      }
      backendProcess = null;
    });
  } catch (err) {
    showError('Backend baslatilamadi', String(err));
    return;
  }

  await waitForBackendAndLoad();
}

async function waitForBackendAndLoad(timeoutMs = 20000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (await pingBackend()) {
      if (mainWindow) mainWindow.loadURL(DASHBOARD_URL);
      startMainStatusPolling();
      return;
    }
    await sleep(300);
  }

  showError(
    'Backend zamaninda yanit vermedi',
    `${DASHBOARD_URL} adresi ${timeoutMs / 1000} saniye icinde yanit vermedi. Konsol/Gorev Yoneticisi uzerinden Synx.Telemetry.Backend.exe'nin calisip calismadigini kontrol edin.`
  );
}

function pingBackend() {
  return new Promise((resolve) => {
    const req = http.get(DASHBOARD_URL, { timeout: 1000 }, (res) => {
      res.resume();
      resolve(true);
    });
    req.on('error', () => resolve(false));
    req.on('timeout', () => {
      req.destroy();
      resolve(false);
    });
  });
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function showError(title, detail) {
  if (!mainWindow) return;
  mainWindow.loadURL(errorScreenUrl(title, detail));
}

function loadingScreenUrl(message) {
  const intro = getIntroScript();
  const logoDataUrl = getIntroLogoDataUrl();
  const body = intro ? `
    <style>
      html,body{height:100%;margin:0;background:#111}
      #introHost{position:absolute;inset:0}
      #msg{position:absolute;left:0;right:0;bottom:64px;text-align:center;
        font-family:Segoe UI,system-ui,sans-serif;font-size:13px;letter-spacing:.08em;color:#b8b8b8}
    </style>
    <div id="introHost"></div>
    <div id="msg">${message}</div>
    <script>${intro}<\/script>
    <script>mountSynxIntro(document.getElementById('introHost'), { loop: true, logoSrc: ${JSON.stringify(logoDataUrl || 'logo.svg')} });<\/script>
  ` : `
    <style>
      html,body{height:100%;margin:0;background:#0a0a0a;color:#f2f2f2;
        font-family:Segoe UI,system-ui,sans-serif;display:flex;align-items:center;
        justify-content:center;flex-direction:column;gap:16px}
      .spinner{width:40px;height:40px;border-radius:50%;
        border:3px solid #2a2a2a;border-top-color:#ff6a00;
        animation:spin 0.9s linear infinite}
      @keyframes spin{to{transform:rotate(360deg)}}
      p{font-size:14px;color:#b8b8b8;letter-spacing:.02em}
    </style>
    <div class="spinner"></div><p>${message}</p>
  `;
  return `data:text/html;charset=utf-8,${encodeURIComponent(`
    <!doctype html>
    <html><head><meta charset="utf-8"><title>Synx Telemetry</title></head>
    <body>${body}</body></html>
  `)}`;
}

function errorScreenUrl(title, detail) {
  const escape = (s) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  return `data:text/html;charset=utf-8,${encodeURIComponent(`
    <!doctype html>
    <html><head><meta charset="utf-8"><title>Synx Telemetry</title>
    <style>
      html,body{height:100%;margin:0;background:#0a0a0a;color:#f2f2f2;
        font-family:Segoe UI,system-ui,sans-serif;display:flex;align-items:center;
        justify-content:center}
      .box{max-width:640px;padding:32px;border:1px solid #2a2a2a;border-radius:8px}
      h1{font-size:18px;color:#ff6a00;margin:0 0 12px}
      pre{white-space:pre-wrap;font-size:13px;color:#d0d0d0;line-height:1.5;
        font-family:Consolas,monospace}
    </style></head>
    <body><div class="box"><h1>${escape(title)}</h1><pre>${escape(detail)}</pre></div></body></html>
  `)}`;
}

/** LAN'daki diger cihazlarin (telefon) bu makineye erisebilecegi ilk IPv4 adresini bulur. */
function getLanIp() {
  const nets = os.networkInterfaces();
  for (const ifaceList of Object.values(nets)) {
    for (const net of ifaceList || []) {
      if (net.family === 'IPv4' && !net.internal) {
        return net.address;
      }
    }
  }
  return null;
}

/** http://<lan-ip>:8181/api/status adresinden bagli istemci sayisini okur, hata olursa null doner. */
/** Bagli cihaz listesi (ad/IP/MAC) - yalnizca bu PC'den, backend'in /api/clients ucundan. */
async function fetchDevices() {
  const r = await backendRequest('GET', '/api/clients');
  return r.status === 200 && Array.isArray(r.json) ? r.json : null;
}

function fetchConnectedClientCount(lanUrl) {
  return new Promise((resolve) => {
    const req = http.get(`${lanUrl}/api/status`, { timeout: 1500 }, (res) => {
      let body = '';
      res.on('data', (chunk) => { body += chunk; });
      res.on('end', () => {
        try {
          resolve(JSON.parse(body).connectedClients ?? null);
        } catch {
          resolve(null);
        }
      });
    });
    req.on('error', () => resolve(null));
    req.on('timeout', () => { req.destroy(); resolve(null); });
  });
}

/** Ana penceredeki bindirme butonuna (connect-overlay-preload.js) bagli cihaz
 * sayisini 2.5 saniyede bir gonderir. Sadece bir kez baslatilir. */
function startMainStatusPolling() {
  if (mainStatusTimer) return;
  const tick = async () => {
    if (!mainWindow) return;
    // Yalnizca UZAK cihazlar sayilir; bu bilgisayarin kendi baglantilari (bu pencere dahil) sayilmaz.
    const devices = await fetchDevices();
    const count = devices ? devices.filter((d) => !d.isThisPc).length : null;
    const auth = await backendRequest('GET', '/api/auth');
    mainWindow.webContents.send('synx:connect-status', { count, passwordRequired: !!(auth.json && auth.json.required) });
  };
  mainStatusTimer = setInterval(tick, 2500);
  tick();
}

ipcMain.on('synx:open-connect-window', () => openConnectWindow());
ipcMain.on('synx:open-password-window', () => openPasswordWindow());

// ---- Istege bagli parola (Baglanti > Parola Ayarla) -------------------------------------
// Parola yalnizca backend'e (127.0.0.1) iletilir; backend tuzlu bir ozetini saklar. Bu PC
// parola SORMAZ, yalniz telefon/LAN istemcileri sorar.
let passwordWindow = null;

function backendRequest(method, urlPath, body) {
  return new Promise((resolve) => {
    const data = body ? Buffer.from(JSON.stringify(body)) : null;
    const headers = { 'X-Synx-Local': '1' };
    if (data) { headers['Content-Type'] = 'application/json'; headers['Content-Length'] = data.length; }
    const req = http.request({ host: '127.0.0.1', port: PORT, path: urlPath, method, headers, timeout: 3000 }, (res) => {
      let b = '';
      res.on('data', (c) => { b += c; });
      res.on('end', () => {
        let json = null;
        try { json = JSON.parse(b); } catch { /* govde yok */ }
        resolve({ status: res.statusCode, json });
      });
    });
    req.on('error', () => resolve({ status: 0, json: null }));
    req.on('timeout', () => { req.destroy(); resolve({ status: 0, json: null }); });
    if (data) req.write(data);
    req.end();
  });
}

const fromPasswordWindow = (e) => passwordWindow && !passwordWindow.isDestroyed() && e.sender === passwordWindow.webContents;

ipcMain.handle('synx:password-state', async (e) => {
  if (!fromPasswordWindow(e)) return null;
  const r = await backendRequest('GET', '/api/auth');
  return r.json ? { required: !!r.json.required } : null;
});

ipcMain.handle('synx:password-set', async (e, pw) => {
  if (!fromPasswordWindow(e)) return { ok: false, error: 'Yetkisiz' };
  if (typeof pw !== 'string' || (pw.length > 0 && (pw.length < 4 || pw.length > 64))) {
    return { ok: false, error: 'Parola 4-64 karakter olmali.' };
  }
  const r = await backendRequest('POST', '/api/password', { password: pw });
  if (r.status === 200) return { ok: true, required: !!(r.json && r.json.required) };
  if (r.status === 0) return { ok: false, error: 'Sunucuya ulasilamadi.' };
  return { ok: false, error: (r.json && r.json.error) || `Hata ${r.status}` };
});

function openPasswordWindow() {
  if (passwordWindow) {
    passwordWindow.focus();
    return;
  }
  passwordWindow = new BrowserWindow({
    width: 380,
    height: 360,
    resizable: false,
    minimizable: false,
    maximizable: false,
    title: 'Parola Ayarla',
    backgroundColor: '#0a0a0a',
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      preload: path.join(__dirname, 'password-preload.js'),
    },
  });
  passwordWindow.setMenu(null);
  passwordWindow.loadURL(`data:text/html;charset=utf-8,${encodeURIComponent(`<!doctype html><html><head><meta charset="utf-8"><style>
    body{margin:0;padding:22px;background:#0a0a0a;color:#eee;font-family:Segoe UI,Arial,sans-serif;font-size:14px}
    h1{font-size:17px;margin:0 0 6px}
    p{color:#999;font-size:12px;line-height:1.5;margin:6px 0 12px}
    #st{font-weight:600;margin:10px 0}
    input{width:100%;box-sizing:border-box;padding:10px;border-radius:8px;border:1px solid #333;background:#141414;color:#eee;font-size:15px}
    button{margin-top:10px;padding:9px 14px;border:0;border-radius:8px;font-weight:700;cursor:pointer}
    #save{background:#3f9dff;color:#0a0a0a} #rm{background:#2a2a2a;color:#eee;margin-left:8px}
    #msg{margin-top:12px;font-size:12px;min-height:2.6em;color:#9fd}
  </style></head><body>
    <h1>Parola Ayarla</h1>
    <p>Parola ayarlarsan, ayni agdaki telefonlar baglanirken bir kez parola sorar. Bu bilgisayardaki pencere parola sormaz. Parola bos birakilirsa koruma kapali kalir.</p>
    <div id="st">Kontrol ediliyor...</div>
    <input id="pw" type="password" maxlength="64" placeholder="Yeni parola (4-64 karakter)" autocomplete="new-password">
    <div><button id="save">Kaydet</button><button id="rm" style="display:none">Korumayi kaldir</button></div>
    <div id="msg"></div>
    <script>
      const st = document.getElementById('st'), pw = document.getElementById('pw'), msg = document.getElementById('msg'), rm = document.getElementById('rm');
      async function refresh() {
        const s = await window.synxPw.getState();
        st.textContent = s ? (s.required ? 'Parola korumasi: ACIK' : 'Parola korumasi: kapali') : 'Sunucuya ulasilamiyor';
        rm.style.display = s && s.required ? '' : 'none';
      }
      document.getElementById('save').onclick = async () => {
        if (!pw.value) { msg.textContent = 'Once bir parola yaz.'; return; }
        const r = await window.synxPw.set(pw.value);
        msg.textContent = r.ok ? 'Kaydedildi. Bagli telefonlarin baglantisi kesildi; parolayi yeniden girecekler.' : r.error;
        if (r.ok) pw.value = '';
        refresh();
      };
      rm.onclick = async () => {
        const r = await window.synxPw.set('');
        msg.textContent = r.ok ? 'Parola korumasi kapatildi.' : r.error;
        refresh();
      };
      refresh();
    <\/script></body></html>`)}`);
  passwordWindow.on('closed', () => { passwordWindow = null; });
}

/** "Baglanti > Telefon Bagla" menusunden acilan, LAN adresini QR + metin olarak gosteren, bagli
 * cihaz sayisini 2 saniyede bir yenileyen kucuk bir pencere. Dashboard'un kendi HTML/JS/CSS'ine
 * DOKUNMAZ - tamamen ayri, bagimsiz bir Electron penceresidir. */
async function openConnectWindow() {
  if (connectWindow) {
    connectWindow.focus();
    return;
  }

  const lanIp = getLanIp();
  const lanUrl = lanIp ? `http://${lanIp}:${PORT}` : DASHBOARD_URL;
  const qrDataUrl = await QRCode.toDataURL(lanUrl, { margin: 1, width: 220 });

  connectWindow = new BrowserWindow({
    width: 320,
    height: 600,
    resizable: false,
    minimizable: false,
    maximizable: false,
    title: 'Telefon Bagla',
    backgroundColor: '#0a0a0a',
    autoHideMenuBar: true,
    parent: mainWindow || undefined,
    webPreferences: { contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  connectWindow.setMenu(null);
  connectWindow.loadURL(connectScreenUrl(lanUrl, qrDataUrl));

  const tick = async () => {
    if (!connectWindow) return;
    const devices = await fetchDevices();
    updateConnectStatus(devices ? devices.filter((d) => !d.isThisPc).length : null, devices);
  };
  connectStatusTimer = setInterval(tick, 2000);
  tick();

  connectWindow.on('closed', () => {
    connectWindow = null;
    if (connectStatusTimer) {
      clearInterval(connectStatusTimer);
      connectStatusTimer = null;
    }
  });
}

function updateConnectStatus(count, devices) {
  if (!connectWindow) return;
  const connected = typeof count === 'number' && count > 0;
  const label = typeof count !== 'number' ? 'Sunucuya ulasilamiyor' : connected ? `${count} uzak cihaz bagli` : 'Bagli uzak cihaz yok';
  // Ag kaynakli metinler (cihaz adi, User-Agent) koda gomulmeden once JSON olarak kacislanir;
  // sayfa bunlari yalnizca textContent ile yazar.
  const json = (v) => JSON.stringify(v).replace(/\u2028/g, '\\u2028').replace(/\u2029/g, '\\u2029');
  connectWindow.webContents
    .executeJavaScript(
      `(function(){
        var dot = document.getElementById('dot'), label = document.getElementById('label');
        if (dot && label) { dot.className = 'dot ${connected ? 'on' : 'off'}'; label.textContent = ${json(label)}; }
        if (window.renderDevices) window.renderDevices(${json(devices || [])});
      })();`
    )
    .catch(() => {});
}

function connectScreenUrl(lanUrl, qrDataUrl) {
  const escape = (s) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  return `data:text/html;charset=utf-8,${encodeURIComponent(`
    <!doctype html>
    <html><head><meta charset="utf-8"><title>Telefon Bagla</title>
    <style>
      html,body{height:100%;margin:0;background:#0a0a0a;color:#f2f2f2;
        font-family:Segoe UI,system-ui,sans-serif;display:flex;overflow-x:hidden}
      .box{display:flex;flex-direction:column;align-items:center;gap:12px;padding:20px;text-align:center;margin:auto}
      img{width:176px;height:176px;border-radius:8px;background:#fff;padding:10px}
      p{margin:0;font-size:12px;color:#8a8a8a}
      .url{font-size:13px;color:#e8e8e8;word-break:break-all}
      .status{display:flex;align-items:center;gap:8px;font-size:12px;padding:8px 14px;border-radius:999px;
        border:1px solid #2a2a2a;background:#141414}
      .dot{width:8px;height:8px;border-radius:50%;flex:none}
      .dot.on{background:#3ddc84;box-shadow:0 0 8px #3ddc84}
      .dot.off{background:#5a5a5a}
      .status{cursor:pointer;user-select:none}
      .status:hover{border-color:#3a3a3a}
      #chev{color:#777;font-size:10px}
      .box{width:100%;box-sizing:border-box}
      .devs{width:100%;max-height:150px;overflow-y:auto;text-align:left;font-size:12px}
      .devs .grp{margin:8px 0 4px;color:#777;font-size:10px;text-transform:uppercase;letter-spacing:.06em}
      .devs .dev{padding:8px 10px;margin-bottom:6px;border:1px solid #2a2a2a;border-radius:8px;background:#141414}
      .devs .nm{font-weight:600;color:#f2f2f2;word-break:break-all}
      .devs .sub{color:#9a9a9a;font-size:11px;margin-top:2px;word-break:break-all}
      .devs .empty{color:#777;padding:6px 2px}
    </style></head>
    <body>
      <div class="box">
        <img src="${qrDataUrl}" alt="QR">
        <p>Telefonunla bu QR'i tara veya adresi gir</p>
        <div class="url">${escape(lanUrl)}</div>
        <div class="status" id="statusRow" role="button" tabindex="0" title="Cihaz ayrintilarini goster"><span class="dot off" id="dot"></span><span id="label">Kontrol ediliyor...</span><span id="chev">&#9662;</span></div>
        <div class="devs" id="devs" hidden></div>
        <p style="font-size:11px;color:#777;margin:10px 0 0">Parola icin ana penceredeki kilit dugmesini kullan; ayarladiysan telefon bir kez parola sorar.</p>
      </div>
      <script>
        (function () {
          var row = document.getElementById('statusRow'), box = document.getElementById('devs'),
              chev = document.getElementById('chev'), open = false, last = [];
          function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
          function ago(iso) {
            var s = Math.max(0, Math.round((Date.now() - new Date(iso).getTime()) / 1000));
            if (s < 60) return s + ' sn once';
            if (s < 3600) return Math.round(s / 60) + ' dk once';
            return Math.round(s / 3600) + ' sa once';
          }
          function render() {
            box.textContent = '';
            if (!last.length) { box.appendChild(el('div', 'empty', 'Bagli cihaz yok')); return; }
            [['Uzak cihazlar', last.filter(function (d) { return !d.isThisPc; })],
             ['Bu bilgisayar', last.filter(function (d) { return d.isThisPc; })]].forEach(function (g) {
              if (!g[1].length) return;
              box.appendChild(el('div', 'grp', g[0]));
              g[1].forEach(function (d) {
                var card = el('div', 'dev');
                card.appendChild(el('div', 'nm', (d.isThisPc ? '\u{1F4BB} ' : '\u{1F4F1} ') + d.name));
                card.appendChild(el('div', 'sub', [d.device, d.browser].filter(Boolean).join(' \u00b7 ')));
                card.appendChild(el('div', 'sub', 'IP: ' + d.ip + (d.mac ? '   MAC: ' + d.mac : '')));
                card.appendChild(el('div', 'sub', 'Baglandi: ' + ago(d.connectedAt)));
                box.appendChild(card);
              });
            });
          }
          function toggle() { open = !open; box.hidden = !open; chev.textContent = open ? '\u25B4' : '\u25BE'; if (open) render(); }
          row.onclick = toggle;
          row.onkeydown = function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle(); } };
          window.renderDevices = function (list) { last = list || []; if (open) render(); };
        })();
      <\/script>
    </body></html>
  `)}`;
}

/** "Yardim > Kurulum Rehberi" menusunden acilan, kurulum sirasinda otomatik yapilanlari
 * (port izni, ETS2 eklentisi) ve manuel dustugu durumlarda yapilmasi gerekenleri anlatan
 * bagimsiz bir pencere. Dashboard'un kendi HTML/JS/CSS'ine DOKUNMAZ. */
function openHelpWindow() {
  if (helpWindow) {
    helpWindow.focus();
    return;
  }
  helpWindow = new BrowserWindow({
    width: 560,
    height: 660,
    minimizable: true,
    maximizable: false,
    title: 'Kurulum Rehberi',
    backgroundColor: '#0a0a0a',
    autoHideMenuBar: true,
    parent: mainWindow || undefined,
    webPreferences: { contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  helpWindow.setMenu(null);
  helpWindow.loadURL(helpScreenUrl());
  helpWindow.on('closed', () => { helpWindow = null; });
}

function helpScreenUrl() {
  return `data:text/html;charset=utf-8,${encodeURIComponent(`
    <!doctype html>
    <html><head><meta charset="utf-8"><title>Kurulum Rehberi</title>
    <style>
      html,body{margin:0;background:#0a0a0a;color:#f2f2f2;font-family:Segoe UI,system-ui,sans-serif;
        font-size:13px;line-height:1.6;padding:24px 28px}
      h1{font-size:17px;color:#ff6a00;margin:0 0 14px}
      h2{font-size:13px;color:#e8e8e8;margin:20px 0 6px;letter-spacing:.03em}
      p,li{color:#c8c8c8}
      code{background:#1a1a1a;border:1px solid #2a2a2a;border-radius:4px;padding:1px 6px;
        font-family:Consolas,monospace;font-size:12px;color:#3ddc84;word-break:break-all}
      ul{margin:6px 0;padding-left:20px}
    </style></head>
    <body>
      <h1>Synx Telemetry - Kurulum Rehberi</h1>
      <p>Kurulum sirasinda 8181 portu izni ve (bulunabilirse) ETS2 telemetri
      eklentisi otomatik olarak ayarlanir. Bir sorun yasarsaniz asagidaki
      adimlari kontrol edin.</p>

      <h2>Assetto Corsa</h2>
      <p>Ekstra bir kurulum gerekmez - oyunu acip surmeye baslamaniz yeterli.</p>

      <h2>Euro Truck Simulator 2</h2>
      <p>Telemetri icin RenCloud/scs-sdk-plugin gerekir. Kurulum, ETS2'yi
      varsayilan Steam konumunda bulursa bunu otomatik kurar. Farkli bir
      konumdaysa (ör. baska bir surucudeki Steam kutuphanesi) elle kurun:</p>
      <ul>
        <li><code>github.com/RenCloud/scs-sdk-plugin</code> Releases sekmesinden son surumu indirin</li>
        <li>Zip icindeki <code>bin/win_x64/plugins/scs-telemetry.dll</code> dosyasini</li>
        <li><code>...\\Euro Truck Simulator 2\\bin\\win_x64\\plugins\\</code> klasorune kopyalayin</li>
      </ul>

      <h2>"Baglanti kurulamiyor" / port hatasi</h2>
      <p>8181 portu icin Windows izni eksikse, Yonetici olarak bir PowerShell/CMD
      acip su komutu bir kez calistirin:</p>
      <p><code>netsh http add urlacl url=http://+:8181/ user=Everyone</code></p>

      <h2>Oyun Yonetici olarak calisiyorsa</h2>
      <p>Oyunu Yonetici olarak calistiriyorsaniz, Synx Telemetry'yi de Yonetici
      olarak calistirmaniz gerekir - aksi halde Button Box tuslari oyuna
      ulasmaz (Windows UIPI korumasi, sessizce yoksayilir).</p>
    </body></html>
  `)}`;
}

function buildMenu() {
  const template = [
    {
      label: 'Gorunum',
      submenu: [
        { label: 'Yeniden Yukle', accelerator: 'CmdOrCtrl+R', click: () => mainWindow?.loadURL(DASHBOARD_URL) },
        { label: 'Gelistirici Araclari', accelerator: 'F12', click: () => mainWindow?.webContents.toggleDevTools() },
        { type: 'separator' },
        { label: 'Tam Ekran', accelerator: 'F11', click: () => mainWindow?.setFullScreen(!mainWindow.isFullScreen()) },
      ],
    },
    {
      label: 'Baglanti',
      submenu: [
        { label: 'Telefon Bagla (QR)', click: () => openConnectWindow() },
        { label: 'Parola Ayarla...', click: () => openPasswordWindow() },
      ],
    },
    {
      label: 'Pencere',
      submenu: [
        { role: 'minimize', label: 'Simge Durumuna Kucult' },
        { role: 'close', label: 'Kapat' },
      ],
    },
    {
      label: 'Yardim',
      submenu: [
        { label: 'Kurulum Rehberi', click: () => openHelpWindow() },
      ],
    },
  ];
  Menu.setApplicationMenu(Menu.buildFromTemplate(template));
}

app.on('window-all-closed', () => {
  app.quit();
});

app.on('before-quit', () => {
  if (backendStartedByUs && backendProcess) {
    // Native AOT exe alt surec olusturmaz (sifir NuGet bagimliligi, tek process) -
    // dogrudan sonlandirmak yeterli ve guvenlidir.
    backendProcess.kill();
    backendProcess = null;
  }
});

app.on('activate', () => {
  if (BrowserWindow.getAllWindows().length === 0) {
    createWindow();
    ensureBackendRunning();
  }
});
