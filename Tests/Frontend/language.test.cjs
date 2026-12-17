const { readFileSync, readdirSync } = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const source = readFileSync(path.join(root, 'PreviewAssets/components/language.js'), 'utf8');
const sandbox = { window: {} };
const exposed = source.replace(/    if \(document.readyState === "loading"\)[\s\S]*?\}\)\(\);\s*$/, `
    globalThis.copyTest = { translated, localize, translations };
})();`);
assert.notEqual(exposed, source, 'Expose pure localization functions without starting a browser');
vm.runInNewContext(exposed, sandbox);
const { translated, localize, translations } = sandbox.copyTest;
for (const key of ['Home', 'Product photo', 'Costs after the supplier price', 'Should I buy this new product?',
    'Earnings & commissions', 'Purchase details', 'Cash net of order cost', 'Selection width (%)']) {
    assert.match(translated(key), /[\u0600-\u06ff]/u, key);
}
const reason = translated('After costs, your profit would be -283.3% of the selling price. This check needs at least 10%.');
assert.match(reason, /[\u0600-\u06ff]/u);
assert.ok(reason.includes('-283.3%') && reason.includes('10%'), 'Financial calculations stay intact');
assert.doesNotMatch(reason, /After costs|selling price/);
const money = translated('JOD 2,300.00');
assert.ok(money.includes('2,300.00') && money.includes('دينار'));
const speed = translated('At about 2.57 items a day, the full order could take 39 days to sell.');
assert.ok(speed.includes('2.57') && speed.includes('39'));
assert.doesNotMatch(speed, /items|days|order/);
const compound = translated('You could make JOD 3.00 per item after costs. That is 50% of the selling price. The minimum is 10%.');
assert.doesNotMatch(compound, /could|make|item|costs|selling|minimum/i, 'Currency templates must not swallow an entire paragraph');
assert.ok(compound.includes('3.00') && compound.includes('50%') && compound.includes('10%'));
const stock = translated('Based on what you entered, you have no similar items available to sell.');
assert.doesNotMatch(stock, /items|sell|entered/);
assert.equal(translated('Winter Knitted Gloves'), 'Winter Knitted Gloves', 'Merchant names are not rewritten');
const node = { nodeValue: 'Purchase details', parentElement: { matches: () => false } };
localize(node, '', 'ar');
assert.match(node.nodeValue, /[\u0600-\u06ff]/u);
localize(node, '', 'en');
assert.equal(node.nodeValue, 'Purchase details', 'Switching back restores original content');
node.nodeValue = 'JOD 8.50';
localize(node, '', 'ar');
assert.ok(node.nodeValue.includes('8.50'));
node.nodeValue = 'JOD 17.00';
localize(node, '', 'ar');
localize(node, '', 'en');
assert.equal(node.nodeValue, 'JOD 17.00', 'Live updates replace the original rather than restoring stale data');
assert.ok(translations.size > 1000, 'Shared dictionary includes page and report copy');
assert.doesNotMatch(source, /const excluded = '[^']*\bsvg\b/, 'Inline chart text participates in translation');
const staticCopy = new Set();
function checkViews(folder) {
    for (const entry of readdirSync(folder, { withFileTypes: true })) {
        const file = path.join(folder, entry.name);
        if (entry.isDirectory()) { checkViews(file); continue; }
        if (!file.endsWith('.cshtml')) continue;
        const html = readFileSync(file, 'utf8').replace(/<(script|style)\b[^>]*>[\s\S]*?<\/\1>/gi, '').replace(/<!--[\s\S]*?-->/g, '');
        for (const match of html.matchAll(/>([^<>]+)</g)) {
            const key = match[1].replace(/&amp;/g, '&').replace(/&nbsp;/g, ' ').replace(/\s+/g, ' ').trim().replace(/^[←→↗ ]+|[←→↗ ]+$/g, '');
            if (!/^[A-Z][A-Za-z0-9 .,!?&:()%/’–-]+$/.test(key) || key.length < 4) continue;
            if (['Model.', 'item.', '?.', 'else if', 'DateTime.', 'new '].some(value => key.includes(value))) continue;
            if (/^(?:stock\s?mind(?:\sai)?|mind|paypal)$/i.test(key)) continue;
            staticCopy.add(key);
        }
    }
}
checkViews(path.join(root, 'Views'));
const missing = [...staticCopy].filter(key => translated(key) === key);
assert.deepEqual(missing, [], 'Static page copy must have an Arabic translation; merchant values and brand names are excluded');
console.log('PASS shared Arabic copy, report templates, chart labels, numbers, names, live updates and English restoration');
console.log(`PASS Arabic coverage for ${staticCopy.size} distinct static page labels`);
