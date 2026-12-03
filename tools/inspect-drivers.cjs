const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '..', 'research');
fs.mkdirSync(root, { recursive: true });
const asarPath = 'C:/Users/Together/Downloads/新建文件夹/EWEADN E-HUB/resources/app.asar';
const buf = fs.readFileSync(asarPath);
const headerSize = buf.readUInt32LE(4);
const header = JSON.parse(buf.subarray(16, 16 + buf.readUInt32LE(12)).toString());
let files = [];
function walk(tree, prefix = '') {
  for (const [name, entry] of Object.entries(tree.files || {})) {
    const rel = prefix + name;
    if (entry.files) walk(entry, rel + '/');
    else {
      files.push({ path: rel, size: entry.size, unpacked: entry.unpacked });
      if (!entry.unpacked && !rel.startsWith('node_modules/') && /\.(js|json|html|map)$/.test(rel)) {
        const dest = path.join(root, 'ehub', rel);
        fs.mkdirSync(path.dirname(dest), { recursive: true });
        fs.writeFileSync(dest, buf.subarray(8 + headerSize + Number(entry.offset), 8 + headerSize + Number(entry.offset) + entry.size));
      }
    }
  }
}
walk(header);
fs.writeFileSync(path.join(root, 'asar-files.json'), JSON.stringify(files, null, 2));
console.log(JSON.stringify(files.filter(f => !f.path.startsWith('node_modules/')).map(f => ({path:f.path,size:f.size}))).slice(0, 18000));
const mouse = 'D:/重要APP/TRM_App_ML6Pro/Sys64';
for (const name of ['HIDUsb.dll', 'TRM_App_ML6Pro.exe', 'worker.obj', 'dialogmain.obj']) {
  if (!fs.existsSync(path.join(mouse,name))) continue;
  const data = fs.readFileSync(path.join(mouse, name));
  const strings = data.toString('latin1').match(/[\x20-\x7e]{5,}/g) || [];
  fs.writeFileSync(path.join(root, name + '.strings.txt'), strings.join('\n'));
}
