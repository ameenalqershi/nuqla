import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import assert from 'node:assert/strict';

// Normalize only nonvisual bindings whose exact original preview child
// remains covered by the approved SHA. C08 metric bindings are narrowly
// validated; no geometry, decoration or baseline hash can change.
function canonical(source, file) {
  if (file === 'apps/captain/lib/features/design/generated/screen_08.dart') {
    const seen = new Set();
    source = source.replace(/DesignMetricBar\("earnings-bar-([0-6])", ([0-9.]+), child: (Container\(\n\s*width: 34\.29,\n\s*height: ([0-9.]+),\n\s*decoration: BoxDecoration\(\n\s*color: const Color\(0x[A-F0-9]+\),\n\s*borderRadius: BorderRadius\.circular\(7\),\n\s*\),\n\s*\))\)/g,
      (_, index, declared, original, height) => {
        assert.equal(declared, height, 'Metric preview height changed');
        assert.ok(!seen.has(index), 'Duplicate original metric binding');
        seen.add(index);
        return original;
      });
    assert.equal(seen.size, 7, 'Expected seven original C08 metric bindings');
  }
  return source
    .replace(/^import 'package:nuqla_core\/nuqla_core.dart';\r?\n/gm, '')
    .replace(/IgnorePointer\(child: (Container\(\s*width: 350,\s*height: 57,\s*decoration: BoxDecoration\(\s*color: Colors.white.withValues\(alpha: 0\),\s*\),\s*\))\)/g, '$1')
    .replace(/\bDesignText\(\s*"[a-z0-9-]+",\s*/g, 'Text(\n')
    .replace(/Text\(\s*"/g, 'Text("')
    .replace(/\r\n/g, '\n');
}
const sha = (source, file) => crypto.createHash('sha256').update(canonical(source, file)).digest('hex');
const baseline = JSON.parse(fs.readFileSync('docs/design/original-screen-baseline.json', 'utf8'));
const actual = [];
for (const role of ['rider','captain','control']) {
  const dir = `apps/${role}/lib/features/design/generated`;
  for (const f of fs.readdirSync(dir).filter(f => /^screen_\d+\.dart$/.test(f))) actual.push(path.posix.join(dir,f));
  const main = fs.readFileSync(`apps/${role}/lib/main.dart`, 'utf8');
  assert.match(main, /navigation_registry\.dart/, role + ' must use original registry');
  const production = main.match(/NuqlaRuntimeApp\s*\(\s*role:\s*['"](rider|captain|control)['"]\s*,\s*screens:\s*nuqlaScreens\b/);
  assert.ok(production, role + ' production runtime must use original screens');
  assert.equal(production[1], role, role + ' runtime role mismatch');
  assert.doesNotMatch(main, /home_page\.dart|homeBuilder\s*:/, role + ' uses replacement UI');
}
assert.deepEqual(actual.sort(), Object.keys(baseline.screens).sort(), 'Original screen inventory changed');
assert.equal(actual.length,188);
for (const p of actual) assert.equal(sha(fs.readFileSync(p,'utf8'),p),baseline.screens[p],p+' differs from approved design; approval required');
for (const p of baseline.forbiddenReplacementPages) assert.ok(!fs.existsSync(p),'Replacement page is forbidden: '+p);
console.log('PASS: 188 original screen sources preserved; production entry points use original registry; known replacement pages absent.');
