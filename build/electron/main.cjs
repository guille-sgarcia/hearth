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
const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json',
  '.glb': 'model/gltf-binary',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.webp': 'image/webp',
  '.wasm': 'application/wasm',
  '.woff2': 'font/woff2',
  '.map': 'application/json',
}

function neighborhoodResponse(request) {
  const url = new URL(request.url)
  const relative = decodeURIComponent(url.pathname).replace(/^\/+/, '') || 'index.html'
  if (relative.split('/').includes('..')) return new Response('bad path', { status: 400 })
  try {
    const data = readFileSync(path.join(rendererRoot, relative))
    const type = MIME[path.extname(relative).toLowerCase()] || 'application/octet-stream'
    return new Response(data, { headers: { 'content-type': type } })
  } catch {
    return new Response('missing', { status: 404 })
  }
}

function createWindow() {
  const win = new BrowserWindow({
    width: 1440,
    height: 900,
    minWidth: 960,
    minHeight: 600,
    show: false,
    backgroundColor: '#d5e4f2',
    title: 'Hearth',
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
    },
  })
  win.once('ready-to-show', () => win.show())
  win.loadURL('hearth://asset/index.html')
}

app.setName('Hearth')

app.whenReady().then(() => {
  protocol.handle('hearth', neighborhoodResponse)
  createWindow()
  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow()
  })
})

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit()
})
