const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('api', {
  load: () => ipcRenderer.invoke('state:load'),
  save: (data) => ipcRenderer.invoke('state:save', data),
  pick: (type) => ipcRenderer.invoke('dialog:pick', type),
  validate: (item) => ipcRenderer.invoke('item:validate', item),
  forget: (profileId, itemId) => ipcRenderer.invoke('item:forget', profileId, itemId),
  activate: (id) => ipcRenderer.invoke('workspace:activate', id),
  skip: (itemId) => ipcRenderer.invoke('workspace:skip', itemId),
  cancel: () => ipcRenderer.invoke('workspace:cancel'),
  setAutostart: (v) => ipcRenderer.invoke('app:autostart', v),
  openDataFolder: () => ipcRenderer.invoke('app:openData'),
  onProgress: (cb) => ipcRenderer.on('progress', (_e, msg) => cb(msg)),
});
