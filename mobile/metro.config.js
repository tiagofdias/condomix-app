const { getDefaultConfig } = require('expo/metro-config')
const path = require('node:path')

// The texts in English are shared with the web app.
const config = getDefaultConfig(__dirname)
config.watchFolders = [path.join(__dirname, '../web/src')]
module.exports = config
