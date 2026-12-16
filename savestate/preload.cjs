const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('savestate', {
  call: (action, data) => ipcRenderer.invoke('savestate', action, data),
  onRefresh: callback => ipcRenderer.on('refresh', () => callback())
});
