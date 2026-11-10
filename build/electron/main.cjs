const { app, BrowserWindow, protocol } = require('electron')
const { readFileSync } = require('fs')
const path = require('path')

protocol.registerSchemesAsPrivileged([
  {
    scheme: 'hearth',
    privileges: {
      standard: true,
      secure: true,
      supportFetchAPI: true,
      corsEnabled: true,
      stream: true,
    },
  },
])

const rendererRoot = path.join(__dirname, '..', 'renderer')

function meshResponse(request) {
  const url = new URL(request.url)
  const relative = decodeURIComponent(url.pathname).replace(/^\/+/, '')
  if (!relative || relative.split('/').includes('..')) {
    return new Response('bad path', { status: 400 })
  }
  try {
    const data = readFileSync(path.join(rendererRoot, relative))
    const type = relative.endsWith('.glb') ? 'model/gltf-binary' : 'application/octet-stream'
    return new Response(data, { headers: { 'content-type': type } })
  } catch {
    return new Response('missing mesh', { status: 404 })
  }
}

function createWindow() {
  const win = new BrowserWindow({
    width: 1440,
    height: 900,
    minWidth: 960,
    minHeight: 600,
    show: false,
    backgroundColor: '#8eafc6',
    title: 'Hearth',
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
    },
  })
  win.webContents.on('console-message', (_event, _level, message) => {
    if (message.startsWith('hearth-') || message.startsWith('Failed to load Blender')) {
      console.log(message)
    }
  })
  win.once('ready-to-show', () => win.show())
  win.loadFile(path.join(rendererRoot, 'index.html'))
}

app.setName('Hearth')

app.whenReady().then(() => {
  protocol.handle('hearth', meshResponse)
  createWindow()
  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow()
  })
})

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit()
})
