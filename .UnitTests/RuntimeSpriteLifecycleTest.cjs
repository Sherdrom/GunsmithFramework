const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const client = path.join(__dirname, '../.AssemblyCSharpSource/GunsmithFramework/ClientProject');
const forbidden = /\b(?:GraphicsDevice|RenderTarget2D|SetRenderTargets?|GetRenderTargets|IGameThreads)\b|Texture2D\.FromStream|new\s+(?:SpriteBatch|Texture2D)\s*\(/;
function check(directory) {
    for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
        const file = path.join(directory, entry.name);
        if (entry.isDirectory()) { check(file); }
        else if (file.endsWith('.cs')) { assert.doesNotMatch(fs.readFileSync(file, 'utf8'), forbidden, file); }
    }
}
check(client);
console.log('Client rendering uses the host batch and asset loader');
