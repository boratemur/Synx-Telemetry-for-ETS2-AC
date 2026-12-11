// Synx Telemetry - Ana pencere icin "Telefonla Bagla" bindirme katmani (overlay).
//
// Bu preload SADECE Electron kabugu tarafinda calisir; Dashboard'un kendi
// index.html/app.js/style.css dosyalarina HICBIR SEKILDE dokunmaz (onlar
// diskte degismeden kalir, LAN/telefon tarayicisindan acildiklarinda bu
// buton hic gorunmez). Sadece ana pencerede, gercek dashboard sayfasi
// yuklendiginde calisma zamaninda kucuk bir kalici buton ekler.
'use strict';

const { contextBridge, ipcRenderer } = require('electron');

// main.js'teki PORT sabitiyle ayni olmali.
const DASHBOARD_ORIGIN = 'http://localhost:8181';

// app.js bu bayrağı okuyarak tuş atamayı (rebind) yalnızca Electron masaüstü
// penceresinde etkinleştirir — telefon/LAN tarayıcısında bu preload hiç
// çalışmadığından window.synxDesktop tanımsız kalır (navigator.userAgent
// sniffing değil, sahte üretilemeyen gerçek bir sinyal).
contextBridge.exposeInMainWorld('synxDesktop', { isDesktop: true });

window.addEventListener('DOMContentLoaded', () => {
  if (window.location.origin !== DASHBOARD_ORIGIN) return; // yukleniyor/hata ekranlarinda gosterme
  injectConnectButton();
});

function injectConnectButton() {
  const style = document.createElement('style');
  style.textContent = `
    #synx-connect-fab, #synx-password-fab {
      position: fixed;
      right: 20px;
      bottom: 20px;
      z-index: 2147483647;
      width: 52px;
      height: 52px;
      border-radius: 50%;
      border: 1px solid #2a2a2a;
      background: #141414;
      color: #f2f2f2;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 22px;
      cursor: pointer;
      box-shadow: 0 4px 16px rgba(0,0,0,.45);
      transition: transform .15s ease, border-color .15s ease;
    }
    #synx-connect-fab:hover { transform: scale(1.06); border-color: #ff6a00; }
    #synx-password-fab:hover { transform: scale(1.06); border-color: #3f9dff; }
    #synx-password-fab { bottom: 82px; font-size: 20px; }
    .synx-dot {
      position: absolute;
      top: 2px;
      right: 2px;
      width: 12px;
      height: 12px;
      border-radius: 50%;
      background: #5a5a5a;
      border: 2px solid #141414;
    }
    .synx-dot.on { background: #3ddc84; box-shadow: 0 0 6px #3ddc84; }
  `;
  document.head.appendChild(style);

  const fab = document.createElement('div');
  fab.id = 'synx-connect-fab';
  fab.title = 'Telefonla Bagla';
  fab.innerHTML = '\u{1F4F1}<span class="synx-dot" id="synx-connect-dot"></span>';
  fab.addEventListener('click', () => ipcRenderer.send('synx:open-connect-window'));
  document.body.appendChild(fab);

  // Parola (isteğe bağlı): menü çubuğu Alt'a basılana kadar gizli olduğu için ayrıca
  // görünür bir düğme. Yeşil nokta = koruma açık.
  const lock = document.createElement('div');
  lock.id = 'synx-password-fab';
  lock.title = 'Parola Ayarla';
  lock.innerHTML = '\u{1F512}<span class="synx-dot" id="synx-password-dot"></span>';
  lock.addEventListener('click', () => ipcRenderer.send('synx:open-password-window'));
  document.body.appendChild(lock);

  ipcRenderer.on('synx:connect-status', (_event, status) => {
    const pdot = document.getElementById('synx-password-dot');
    if (pdot) pdot.className = `synx-dot ${status?.passwordRequired ? 'on' : ''}`;
    lock.title = status?.passwordRequired ? 'Parola korumasi ACIK (degistir / kaldir)' : 'Parola Ayarla (koruma kapali)';
    const dot = document.getElementById('synx-connect-dot');
    if (!dot) return;
    const connected = typeof status?.count === 'number' && status.count > 0;
    dot.className = `synx-dot ${connected ? 'on' : ''}`;
    fab.title = typeof status?.count !== 'number'
      ? 'Telefonla Bagla'
      : connected
        ? `Telefonla Bagla (${status.count} uzak cihaz bagli)`
        : 'Telefonla Bagla (uzak cihaz yok)';
  });
}
