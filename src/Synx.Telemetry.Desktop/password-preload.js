// Yalnizca "Parola Ayarla" penceresinin preload'u. Sayfaya tam olarak iki islev acar;
// asil istek ana surecte (main.js) yapilir ve gonderen pencere dogrulanir.
const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('synxPw', {
  getState: () => ipcRenderer.invoke('synx:password-state'),
  set: (password) => ipcRenderer.invoke('synx:password-set', String(password)),
});
