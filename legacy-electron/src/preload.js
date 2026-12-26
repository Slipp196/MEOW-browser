const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('hype', {
  action: (name, value) => ipcRenderer.send('browser:action', name, value),
  onState: callback => ipcRenderer.on('browser:state', (_event, state) => callback(state)),
  onFocusAddress: callback => ipcRenderer.on('browser:focus-address', callback)
});
