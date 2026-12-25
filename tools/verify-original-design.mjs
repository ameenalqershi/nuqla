import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import assert from 'node:assert/strict';

// Normalize only nonvisual bindings whose exact original preview child
// remains covered by the approved SHA. C08 metric bindings are narrowly
// validated; no geometry, decoration or baseline hash can change.
// Only the approved map placeholders may be bound. Their complete
// original Container, and every other source byte, remains SHA-checked.
const mapSlots = new Map([
  ["apps/rider/lib/features/design/generated/screen_20.dart",["rider-pickup-map-20",844]],
  ["apps/control/lib/features/design/generated/screen_04.dart",["control-trip-map-04",190,350,245,313]],
  ...[33,34,36].map(n=>[`apps/rider/lib/features/design/generated/screen_${n}.dart`,[`rider-route-map-${n}`,530]]),
  ...['03','04','06'].map(n=>[`apps/captain/lib/features/design/generated/screen_${n}.dart`,[`captain-route-map-${n}`,570]]),
  // Every other drawn map, bound when the owner asked for working maps on all screens.
  ["apps/rider/lib/features/design/generated/screen_02.dart",["rider-home-map-02",690,390,22,13]],
  ["apps/rider/lib/features/design/generated/screen_09.dart",["rider-history-map-09",190,350,245,319]],
  ["apps/rider/lib/features/design/generated/screen_30.dart",["rider-settings-map-30",844,390,0,0]],
  ["apps/rider/lib/features/design/generated/screen_32.dart",["rider-search-map-32",530,390,22,13]],
  ["apps/rider/lib/features/design/generated/screen_04.dart",["rider-fare-map-04",400,390,22,13]],
  ["apps/rider/lib/features/design/generated/screen_05.dart",["rider-fare-map-05",400,390,22,13]],
  ["apps/rider/lib/features/design/generated/screen_06.dart",["rider-fare-map-06",400,390,22,13]],
  ["apps/captain/lib/features/design/generated/screen_01.dart",["captain-home-map-01",630,390,22,13]],
  ["apps/captain/lib/features/design/generated/screen_02.dart",["captain-offer-map-02",380,390,22,13]],
  ["apps/captain/lib/features/design/generated/screen_10.dart",["captain-demand-map-10",844,390,22,13]],
  ["apps/control/lib/features/design/generated/screen_02.dart",["control-fleet-map-02",844,390,22,13]],
]);
// The 22-point icon beside a live row, bound so that it can match what the row says.
const iconSlots = new Map([
  ["apps/control/lib/features/design/generated/screen_03.dart",[["control-trip-icon-0",187],["control-trip-icon-1",263],["control-trip-icon-2",339],["control-trip-icon-3",415],["control-trip-icon-4",491]]],
  ["apps/control/lib/features/design/generated/screen_09.dart",[["control-rider-icon-0",134],["control-rider-icon-1",210],["control-rider-icon-2",286]]],
  ["apps/control/lib/features/design/generated/screen_19.dart",[["support-icon-0",134],["support-icon-1",210],["support-icon-2",286]]],
  ["apps/control/lib/features/design/generated/screen_24.dart",[["control-audit-icon-0",134],["control-audit-icon-1",210],["control-audit-icon-2",286],["control-audit-icon-3",362]]],
  ["apps/captain/lib/features/design/generated/screen_19.dart",[["inbox-captain-icon-0",134],["inbox-captain-icon-1",210],["inbox-captain-icon-2",286]]],
  ["apps/rider/lib/features/design/generated/screen_21.dart",[["saved-icon-0",134],["saved-icon-1",210]]],
  ["apps/rider/lib/features/design/generated/screen_24.dart",[["wallet-icon-0",134],["wallet-icon-1",210],["wallet-icon-2",286],["wallet-icon-3",362]]],
]);
function canonical(source, file) {
  for (const [id,top] of iconSlots.get(file) ?? []) {
    const start=`                left: 329,\n                top: ${top},\n                child: DesignIconSlot("${id}", child: Container(\n                  width: 22,\n                  height: 22,`;
    const end=`\n                )), // NUQLA_ICON_SLOT:${id}\n`;
    assert.equal(source.split(start).length,2,'Expected exact original icon slot opening');
    assert.equal(source.split(end).length,2,'Expected exact original icon slot closing');
    source=source.replace(start,`                left: 329,\n                top: ${top},\n                child: Container(\n                  width: 22,\n                  height: 22,`)
      .replace(end,`\n                ),\n`);
  }
  assert.doesNotMatch(source,/DesignIconSlot\(|NUQLA_ICON_SLOT/,'Unapproved icon slot');
  if (mapSlots.has(file)) {
    const [id,height,width=390,left=22,top=13]=mapSlots.get(file);
    const start=`                child: DesignMapSlot("${id}", child: Container(\n                  width: ${width},\n                  height: ${height},`;
    const end=`                )), // NUQLA_MAP_SLOT:${id}\n              ),\n              Positioned(\n                left: ${left},\n                top: ${top},`;
    assert.equal(source.split(start).length,2,'Expected exact original map slot opening');
    assert.equal(source.split(end).length,2,'Expected exact original map slot closing');
    assert.equal(source.match(/DesignMapSlot\(/g)?.length,1,'Unexpected additional map slot');
    source=source.replace(start,`                child: Container(\n                  width: ${width},\n                  height: ${height},`)
      .replace(end,`                ),\n              ),\n              Positioned(\n                left: ${left},\n                top: ${top},`);
  } else {
    assert.doesNotMatch(source,/DesignMapSlot\(/,'Unapproved map slot');
  }
  if (['apps/captain/lib/features/design/generated/screen_08.dart','apps/captain/lib/features/design/generated/screen_11.dart'].includes(file)) {
    const seen = new Set();
    source = source.replace(/DesignMetricBar\("(earnings|performance)-bar-([0-6])", ([0-9.]+), child: (Container\(\n\s*width: 34\.29,\n\s*height: ([0-9.]+),\n\s*decoration: BoxDecoration\(\n\s*color: const Color\(0x[A-F0-9]+\),\n\s*borderRadius: BorderRadius\.circular\(7\),\n\s*\),\n\s*\))\)/g,
      (_, kind, index, declared, original, height) => {
        assert.equal(kind,file.endsWith("screen_08.dart")?"earnings":"performance","Invalid metric binding");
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
