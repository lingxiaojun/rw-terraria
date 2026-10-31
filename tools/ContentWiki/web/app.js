// 内容百科前端：只读 data.js（window.WIKI，由 tools/ContentWiki 生成），在浏览器里渲染三页：阶段表、Boss、查找。
(() => {
  "use strict";
  const W = window.WIKI;
  const $ = s => document.querySelector(s);
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const store = { get(k, d) { try { const v = localStorage.getItem("rwwiki." + k); return v == null ? d : JSON.parse(v); } catch { return d; } },
                  set(k, v) { try { localStorage.setItem("rwwiki." + k, JSON.stringify(v)); } catch {} } };

  const S = W.settings, MAX = S.maxStage;
  const DIFFS = [["classic", "经典"], ["expert", "专家"], ["master", "大师"]];
  // open：展开的变体组与查找结果
  const state = { view: store.get("view", "stages"), diff: store.get("diff", "master"), msc: store.get("msc", true), q: "", open: new Set() };

  const by = (list, k = "id") => Object.fromEntries(list.map(x => [x[k], x]));
  const regionByCode = by(W.regions, "code"), monsterById = by(W.monsters), bossById = by(W.bosses), npcById = by(W.npcs);
  // MSC 开关：关时隐藏只在 More Slugcats 区域出现的区域、怪、Boss
  const regionMsc = Object.fromEntries(W.regions.map(r => [r.code, !!r.msc]));
  const regionOk = c => state.msc || !regionMsc[c];
  const at = (byStage, n) => { let r = null; for (let i = 1; i <= n; i++) if (byStage?.[i]) r = byStage[i]; return r; };
  const latest = byStage => at(byStage, MAX);
  const regionName = c => regionByCode[c]?.zh || regionByCode[c]?.en || c;
  const monsterName = id => monsterById[id]?.zh || monsterById[id]?.en || id;
  const npcName = id => npcById[id]?.zh || npcById[id]?.en || id;
  const bossName = b => b.zh || b.id;
  // 掉落条件的说明：目前只认 boss
  const whenText = w => !w ? "" : w.boss ? `（打败${esc(bossById[w.boss] ? bossName(bossById[w.boss]) : w.boss)}后）` : "（有条件）";
  const stageRegions = n => W.regions.filter(r => r.tier === n && r.listed && (r.zh || r.en) && regionOk(r.code));
  const stageLabel = n => `阶段 ${n} · ${n === MAX ? "困难模式" : stageRegions(n).map(r => regionName(r.code)).join("、")}`;
  const stageShort = n => n === MAX ? "困难模式" : `阶段 ${n}`;

  const CAT = { melee: "近战", ranged: "远程", magic: "魔法", summon: "召唤", armor: "盔甲", accessory: "饰品", tool: "工具", mount: "坐骑",
    ammo: "弹药", potion: "药水", placeable: "可放置", material: "材料", vanity: "时装", rw: "雨世界", other: "其他" };
  const BUTTON = { help: "帮助", craft: "制作", shop: "商店", heal: "治疗", reforge: "重铸" };
  const ZONE = { dungeon: "地牢", ocean: "海洋", jungle: "丛林", surface: "地表", underground: "地下层", cavern: "洞穴层", sky: "天空" };

  // ---------- 物品 ----------
  const item = id => W.items[id] || {};
  const itemName = id => { const it = item(id); return it.zh || it.en || it.k || ("#" + id); };
  const icon = id => item(id).icon ? `<img src="icons/i${id}.png" alt="">` : "";
  const chip = (id, extra = "") => typeof id === "string" && !/^\d+$/.test(id) ? `<span class="it">${esc(id)}</span>` :
    `<span class="it" data-go="item" data-id="${id}">${icon(id)}<span class="n">${esc(itemName(id))}</span>${extra ? `<span class="src">${esc(extra)}</span>` : ""}</span>`;
  const money = c => {
    c = Math.round(c || 0); if (!c) return "0";
    const out = [];
    for (const [v, n] of [[1000000, "铂"], [10000, "金"], [100, "银"], [1, "铜"]]) if (c >= v) { out.push(Math.floor(c / v) + n); c %= v; }
    return out.join(" ");
  };
  const range = (a, b) => b != null && b !== a ? `${a}–${b}` : `${a}`;
  const qty = e => {
    const q = (e.min ?? 1) === 1 && (e.max ?? 1) === 1 ? "" : `×${range(e.min ?? 1, e.max ?? e.min ?? 1)}`;
    const ex = e.expertMin != null || e.expertMax != null ? `（专家 ×${range(e.expertMin ?? e.min ?? 1, e.expertMax ?? e.max ?? e.expertMin ?? 1)}）` : "";
    return e.chunks ? `${range(e.chunks[0], e.chunks[1])} 份，每份${q || "×1"}${ex}` : q + ex;
  };
  const chance = e => !e.chance || e.chance == 1 ? "必掉" : e.expertChance ? `${e.chance}（专家 ${e.expertChance}）` : String(e.chance);
  const pct = (w, total) => !total ? "" : w / total < 0.01 ? "<1%" : Math.round(w / total * 100) + "%";
  const stationName = t => t == null || t < 0 ? "徒手" : W.recipes.stations?.[t] ? itemName(W.recipes.stations[t]) : `物块 ${t}`;
  const obtainable = new Set(W.recipes.obtainable || []);
  const hasAudit = obtainable.size > 0;
  const canGet = id => !hasAudit || obtainable.has(id);
  const recipesOf = {}, usedIn = {};
  for (const r of W.recipes.kept || []) {
    (recipesOf[r.item] ||= []).push(r);
    for (const q of r.req) if (typeof q === "number") (usedIn[q] ||= []).push(r.item);
  }

  // 掉落规则的附注：仅宝藏袋 / 不进宝藏袋 / 仅大师；多选几
  const dropNote = e => [e.bagOnly && "仅宝藏袋", e.loose && "不进宝藏袋", e.bagUnlessOwned && "已有则袋里不给", e.master && "仅大师"].filter(Boolean);
  const pickNote = e => (e.pick || 1) > 1 ? `${e.oneOf.length} 选 ${e.pick}` : "多选一";

  // 来源：每条带最早可得的阶段（合成与匣子另算）
  const sources = {};
  const addSrc = (id, s) => { if (typeof id === "number" && id > 0) (sources[id] ||= []).push(s); };
  function walkCrate(list, fn, mode) {
    for (const e of list || []) {
      if (!e || typeof e !== "object") continue;
      const m = e.mode || mode;
      for (const id of e.items || []) fn(id, m);
      if (e.rare) for (const id of e.rare.items || []) fn(id, m);
      if (e.hardSwap) for (const id of e.hardSwap.items || []) fn(id, "hard");
      walkCrate(e.then, fn, m);
    }
  }
  function buildSources() {
    for (const m of W.monsters) {
      if (!monsterOk(m)) continue;
      const d = latest(m.byStage) || {}, dr = d.drops;
      if (!dr) continue;
      const boss = m.boss && bossById[m.boss];
      if (boss?.def.disabled) continue;
      const stage = boss ? boss.stage : d.stage || 1, go = boss ? ["boss", boss.id] : ["monster", m.id];
      const kind = boss ? "Boss" : "掉落", nm = monsterName(m.id);
      for (const e of dr.items || []) {
        if (e.item) addSrc(e.item, { kind, text: `${nm} ${chance(e)}${qty(e) ? " " + qty(e) : ""}${dropNote(e).map(n => `（${n}）`).join("")}`, go, stage });
        for (const o of e.oneOf || []) addSrc(o, { kind, text: `${nm} ${chance(e)}（${pickNote(e)}）`, go, stage });
      }
      if (dr.bag) addSrc(dr.bag, { kind, text: `${nm}（专家以上）`, go, stage });
      if (dr.potion) addSrc(dr.potion, { kind, text: `${nm}（治疗药水）`, go, stage });
    }
    for (const [st, pools] of Object.entries(W.pools))
      for (const [name, regions] of Object.entries(pools)) {
        if (!regions || typeof regions !== "object") continue;
        for (const [rc, groups] of Object.entries(regions)) {
          if (!groups || typeof groups !== "object") continue;
          if (rc !== "shared" && !regionOk(rc)) continue;
          const shared = rc === "shared";
          for (const [grp, classes] of Object.entries(groups))
            for (const [cls, ids] of Object.entries(classes || {}))
              if (cls !== "when") for (const id of ids || []) addSrc(id, { kind: "掉落池", text: `${shared ? "公共" : regionName(rc)}${name === "weapons" ? "武器" : "饰品"}池${grp === "hard" ? "（困难）" : ""}`,
                go: shared ? null : ["region", rc], stage: grp === "hard" ? MAX : Math.max(+st, regionByCode[rc]?.tier ?? 1) });
        }
      }
    for (const r of W.regions) {
      if (!regionOk(r.code)) continue;
      for (const [st, x] of Object.entries(r.byStage || {}))
        for (const e of x.drops || []) if (e.item) addSrc(e.item, { kind: "区域掉落", text: `${regionName(r.code)}击杀 ${esc(e.chance || "1")}${whenText(e.when)}`, go: ["region", r.code], stage: Math.max(+st, r.tier || 1) });
    }
    for (const n of W.npcs)
      for (const [st, shop] of Object.entries(n.shops))
        for (const e of shop) if (e.item) addSrc(e.item, { kind: "商店", text: `${npcName(n.id)} ${money(e.price)}`, go: ["npc", n.id], stage: Math.max(+st, n.moveIn || 1) });
    for (const [id, spots] of Object.entries(W.fishing.reach || {})) {
      const first = Math.min(...spots.map(s => s[1]));
      addSrc(+id, { kind: "钓鱼", text: "钓鱼：" + spots.filter(s => s[1] === first).map(s => regionName(s[0])).join("、"), stage: first });
    }
    // 肉前版与困难版各算一条来源，阶段不早于那个版本的匣子本身
    for (const [cid, c] of Object.entries(W.crates.crates || {}))
      walkCrate((c.loop || c.items || []).concat(c.after || []), (id, mode) => {
        if (mode !== "hard") addSrc(id, { kind: "匣子", text: itemName(+cid), go: ["item", +cid], stage: 1, from: +cid });
        if (mode !== "early" && c.hard) addSrc(id, { kind: "匣子", text: itemName(c.hard), go: ["item", c.hard], stage: MAX, from: c.hard });
      });
    for (const r of W.regions) {
      if (!regionOk(r.code)) continue;
      for (const [st, d] of Object.entries(r.byStage))
        for (const o of d.ores || []) for (const id of o.oreItem || [])
          addSrc(id, { kind: "矿", text: regionName(r.code) + (typeof o.tile === "string" ? "（按开局路线）" : ""), go: ["region", r.code], stage: typeof o.tile === "string" ? MAX : Math.max(+st, r.tier) });
    }
    for (const d of S.hive?.drops || []) addSrc(d.item, { kind: "蜂巢", text: "打破蜂巢", stage: 1 });
    // 同 mod 的 ItemSources：挖岩石、砍杆子（开局有镐和斧）、陨石、怪物通用掉落、地图上的生命水晶 / 生命果 / 蛛网 / 落星
    addSrc(3, { kind: "挖掘", text: "挖岩石", stage: 1 });
    addSrc(9, { kind: "挖掘", text: "砍杆子", stage: 1 });
    addSrc(109, { kind: "掉落", text: "雨世界生物 1/12", stage: 1 });
    for (const id of [71, 72, 73, 74, 58, 184]) addSrc(id, { kind: "掉落", text: "怪物通用掉落", stage: 1 });
    for (const id of Object.keys(W.items).map(Number)) if (id >= 100000 && item(id).world) addSrc(id, { kind: "雨世界", text: "雨世界实物", stage: 1 });
    if (S.meteorite) addSrc(116, { kind: "陨石", text: "陨石坠落", stage: S.meteorite.stage || 1 });
    for (const r of W.regions) {
      if (!regionOk(r.code)) continue;
      for (const [st, d] of Object.entries(r.byStage)) {
        const stage = Math.max(+st, r.tier), go = ["region", r.code];
        if (d.lifeCrystals) addSrc(29, { kind: "地图", text: regionName(r.code), go, stage });
        if (d.lifeFruits) addSrc(1291, { kind: "地图", text: regionName(r.code), go, stage });
        if (d.cobwebs) addSrc(150, { kind: "地图", text: regionName(r.code) + "的蛛网", go, stage });
        if (d.starfall) addSrc(75, { kind: "地图", text: regionName(r.code) + "的落星", go, stage });
      }
    }
    for (const r of W.recipes.kept || []) addSrc(r.item, { kind: "合成", text: stationName(r.tile), recipe: r });
  }

  // 一条来源的最早阶段：合成取材料与合成站的最晚，匣子不早于匣子本身。配方有环（如石块与石墙互转），所以整体反复松弛到不动点
  const stageOf = {};
  const itemStage = id => stageOf[id] ?? Infinity;
  function srcStage(s) {
    if (s.recipe) {
      const parts = s.recipe.req.filter(q => typeof q === "number").map(itemStage);
      const st = W.recipes.stations?.[s.recipe.tile];
      if (st) parts.push(itemStage(st));
      return parts.length ? Math.max(1, ...parts) : 1;
    }
    return s.from ? Math.max(s.stage, itemStage(s.from)) : s.stage;
  }
  function solveStages() {
    for (let changed = true; changed;) {
      changed = false;
      for (const [id, list] of Object.entries(sources)) {
        const best = Math.min(...list.map(srcStage));
        if (best < itemStage(id)) { stageOf[id] = best; changed = true; }
      }
    }
  }

  // ---------- 怪的数值（同 Combat/MonsterDefs：成长 + 难度） ----------
  const step = n => { const t = S.growthSteps || []; const i = Math.min(Math.max(n, 1), MAX) - 1; return i < t.length ? t[i] : i; };
  function stats(m, n, diff = state.diff) {
    const d = at(m.byStage, n) || latest(m.byStage); if (!d) return null;
    const boss = !!m.boss, g = d.growth || {}, gs = S.growth || {};
    const lo = v => Array.isArray(v) ? v[0] : (v ?? 0);
    const dmg = Object.fromEntries(Object.entries(d.damage || {}).filter(([k]) => !k.startsWith("_")).map(([k, v]) => [k, lo(v)]));
    const st = d.stage || 0, from = Math.max(st, g.from ?? st);
    const harmless = Object.values(dmg).every(v => !(v > 0));
    const k = boss || st <= 0 || d.critter || harmless || n <= from ? 0 : step(n) - step(from);
    const D = S.difficulty?.[diff] || {}, idx = DIFFS.findIndex(x => x[0] === diff);
    const scale = stat => {
      if (boss && !d.difficulty) return D[stat === "life" ? "bossLife" : "bossDamage"] ?? 1;
      let s = D[stat] ?? 1;
      if (d.difficulty) { if (idx >= 1) s *= d.difficulty.expert?.[stat] ?? 1; if (idx >= 2) s *= d.difficulty.master?.[stat] ?? 1; }
      return s;
    };
    const life = Math.max(1, Math.round(lo(d.life ?? 50) * (1 + (g.life ?? gs.life ?? 0) * k) * scale("life")));
    const defense = Math.round((d.defense ?? 0) + (g.defense ?? gs.defense ?? 0) * k);
    const damage = {};
    for (const [key, v] of Object.entries(dmg)) damage[key] = Math.round(v * (boss ? 1 : 1 + (g.damage ?? gs.damage ?? 0) * k) * scale("damage"));
    const main = damage.default ?? Math.max(0, ...Object.values(damage));
    return { d, life, defense, damage, main };
  }
  const harmless = m => { const s = stats(m, MAX); return !s || !(s.main > 0) || s.d.critter; };
  // 怪在哪些区域出现：泰拉怪看 appear，派生看 spawn，雨世界看原生刷怪表，Boss 看场地
  function monsterRegions(m) {
    const d = latest(m.byStage) || {}, set = new Set();
    for (const a of d.appear || []) for (const r of a.regions || []) set.add(r);
    for (const s of d.spawn || []) for (const r of s.regions || []) set.add(r);
    for (const r of W.regions) if (r.rwSpawns.some(s => s.type === m.id && s.dens)) set.add(r.code);
    if (m.boss) for (const r of [].concat(bossById[m.boss]?.def.region || [])) if (r) set.add(r);
    for (const b of W.bosses) if (!b.def.disabled && (b.def.pillar?.spawns || []).some(s => s.id === m.id)) set.add(b.def.region);
    return [...set];
  }
  const lineageFrom = {};
  for (const s of S.stages) for (const t of s.lineage || []) lineageFrom[t] ??= s.n;
  // 阶段 n 时在该区域能遇到的有威胁的怪
  const regionMonsters = (code, n) => W.monsters.filter(m => !m.boss && !harmless(m) && ((latest(m.byStage) || {}).stage || 1) <= n
    && !(lineageFrom[m.id] > n) && monsterRegions(m).includes(code));
  const monsterMsc = m => { const rs = monsterRegions(m); return rs.length > 0 && rs.every(c => regionMsc[c]); };
  const bossMsc = b => { const rs = [].concat(b.def.region || []); return rs.length > 0 && rs.every(c => regionMsc[c]); };
  const monsterOk = m => state.msc || !monsterMsc(m);
  const bossOk = b => state.msc || !bossMsc(b);

  // ---------- 通用部件 ----------
  const go = (kind, id, text) => `<a data-go="${kind}" data-id="${esc(id)}">${esc(text)}</a>`;
  const seg = (key, opts, cur) => `<span class="seg">${opts.map(([v, t]) => `<button class="${cur === v ? "on" : ""}" data-set="${key}" data-v="${esc(v)}">${esc(t)}</button>`).join("")}</span>`;
  const monIcon = m => m?.icon ? `<img class="ico" src="${esc(m.icon)}" alt="">` : "";
  const mon = m => `<span class="it" data-go="monster" data-id="${esc(m.id)}">${monIcon(m)}<span class="n">${esc(monsterName(m.id))}</span></span>`;

  // =====================================================================
  // 阶段表
  // =====================================================================
  const GEAR_COLS = [["melee", "近战"], ["ranged", "远程"], ["magic", "魔法"], ["summon", "召唤"], ["armor", "盔甲"], ["accessory", "饰品"], ["tool", "工具"]];
  const camel = k => (k || "").match(/[A-Z][a-z0-9]*/g) || [];
  const isTool = it => it.pick || it.axe || it.hammer || it.hook;

  // 本阶段首次可得的装备，每列为若干组；组 = 同配方形状的变体（同合成站、同类、材料种类数相同、内部名后缀相同）
  function gearOf(n) {
    const ids = Object.keys(W.items).map(Number).filter(id => {
      const it = item(id);
      return GEAR_COLS.some(c => c[0] === it.cat) && (it.cat !== "tool" || isTool(it)) && canGet(id) && itemStage(id) === n;
    });
    const unit = (ids, name) => ({ ids, name, value: ids.reduce((s, id) => s + (item(id).value || 0), 0) });
    const cols = {};
    for (const [cat] of GEAR_COLS) {
      const mine = ids.filter(id => item(id).cat === cat);
      let units;
      if (cat === "armor") {
        // 盔甲先按内部名首词合成套装
        const sets = {};
        for (const id of mine) { const t = camel(item(id).k); (sets[t.length > 1 ? t[0] : item(id).k] ||= []).push(id); }
        units = Object.values(sets).map(p => {
          p.sort((a, b) => (item(a).slot ?? 9) - (item(b).slot ?? 9));
          if (p.length === 1) return unit(p, itemName(p[0]));
          const names = p.map(itemName);
          let pre = names[0];
          for (const x of names) while (!x.startsWith(pre)) pre = pre.slice(0, -1);
          return unit(p, pre ? pre + "套装" : names[0]);
        });
      } else units = mine.map(id => unit([id], itemName(id)));
      const shape = u => {
        const keys = u.ids.map(id => {
          const r = recipesOf[id]?.[0], t = camel(item(id).k);
          return r && t.length > 1 ? `${r.tile}|${r.req.length}|${t[t.length - 1]}` : null;
        });
        return keys.every(Boolean) ? `${cat}|${keys.join(",")}` : null;
      };
      const groups = {}, order = [];
      for (const u of units.sort((a, b) => a.value - b.value || a.ids[0] - b.ids[0])) {
        const k = shape(u) || "u" + u.ids[0];
        if (!groups[k]) { groups[k] = []; order.push(k); }
        groups[k].push(u);
      }
      const list = order.map(k => ({ key: `${n}:${k}`, units: groups[k] }));
      if (list.length) cols[cat] = list;
    }
    return cols;
  }

  // 本阶段的来源，至多两条
  function srcText(id, n) {
    const l = (sources[id] || []).filter(s => srcStage(s) === n).map(s => s.text);
    const u = [...new Set(l)];
    return u.slice(0, 2).join("、") + (u.length > 2 ? " 等" : "");
  }
  function unitHtml(u, n) {
    const ics = u.ids.map(icon).join("");
    return `<span class="it" data-go="item" data-id="${u.ids[0]}">${ics}<span class="n">${esc(u.name)}</span></span><span class="src">${esc(srcText(u.ids[0], n))}</span>`;
  }
  function groupHtml(g, n) {
    const [first, ...rest] = g.units;
    if (!rest.length) return `<li>${unitHtml(first, n)}</li>`;
    const open = state.open.has(g.key);
    return `<li>${unitHtml(first, n)} <button class="more" data-tog="${esc(g.key)}">+${rest.length} ${open ? "▾" : "▸"}</button>
      ${open ? `<div class="variants">${rest.map(u => `<div>${unitHtml(u, n)}</div>`).join("")}</div>` : ""}</li>`;
  }

  function regionLine(r, n) {
    const d = at(r.byStage, n) || {};
    const parts = [];
    const entries = W.regions.filter(o => o.tier < r.tier).flatMap(o => o.gates.filter(g => g.to === r.code).map(g => g.need));
    if (entries.length) parts.push(`进入要业力 ${Math.min(...entries)}`);
    if (d.lifeCrystals) parts.push(`生命水晶 ${d.lifeCrystals}`);
    if (d.oreVeinChance < 1) parts.push(`矿脉密度 ${Math.round(d.oreVeinChance * 100)}%`);
    if ((d.pylons || []).length) parts.push(`晶塔 ${d.pylons.length}`);
    const fish = r.fishing || {};
    if (!fish.noFishing) parts.push(fish.junkOnly ? "只钓到垃圾" : `钓鱼 ${(fish.zones || []).map(z => ZONE[z] || z).join("、") || "普通"}`);
    const total = (d.ores || []).reduce((s, o) => s + (o.weight || 0), 0);
    const ores = (d.ores || []).flatMap(o => (o.oreItem || []).map(id => chip(id, pct(o.weight, total)))).join("");
    return `<div class="region"><b>${go("region", r.code, regionName(r.code))}</b>${parts.map(esc).join('<span class="sep">|</span>')}${ores ? `<span class="sep">|</span>${ores}` : ""}</div>`;
  }

  function dropCell(d) {
    const out = [];
    for (const e of d?.drops?.items || []) {
      if (e.item) out.push(chip(e.item, chance(e)));
      else if (e.oneOf) out.push(e.oneOf.map(o => chip(o)).join("") + `<span class="src">${esc(chance(e))}</span>`);
      else if (e.pool) out.push(`<span class="src">${e.pool === "weapons" ? "武器池" : "饰品池"} ${esc(chance(e))}</span>`);
    }
    return out.join(" ");
  }

  function stageSection(n) {
    const regions = stageRegions(n);
    const codes = new Set(regions.map(r => r.code));
    const fresh = W.monsters.filter(m => !m.boss && !harmless(m) && ((latest(m.byStage) || {}).stage || 1) <= n && !(lineageFrom[m.id] > n)
      && monsterRegions(m).some(c => codes.has(c))).map(m => [m, stats(m, n)]).sort((a, b) => b[1].life - a[1].life);
    const freshIds = new Set(fresh.map(([m]) => m.id));
    const older = W.regions.filter(r => r.tier < n && regionOk(r.code)).flatMap(r => regionMonsters(r.code, n)).filter((m, i, a) => !freshIds.has(m.id) && a.indexOf(m) === i)
      .map(m => [m, stats(m, n)]).sort((a, b) => b[1].life - a[1].life);
    const bosses = W.bosses.filter(b => b.stage === n && !b.def.disabled && bossOk(b));
    const cols = gearOf(n);
    const npcs = W.npcs.filter(x => x.moveIn === n && x.kind !== "shop");
    return `<section id="stage-${n}"><h2>${esc(stageLabel(n))}</h2>
      ${regions.map(r => regionLine(r, n)).join("")}
      ${npcs.length ? `<div class="region"><b>新 NPC</b>${npcs.map(x => `<span class="it" data-go="npc" data-id="${x.id}">${x.icon ? `<img src="${x.icon}" alt="">` : ""}<span class="n">${esc(npcName(x.id))}</span></span>`).join("")}</div>` : ""}
      ${bosses.map(b => { const m = monsterById[b.def.monster || b.id], s = m && stats(m, b.stage);
        return `<div class="region"><b>Boss</b>${go("boss", b.id, bossName(b))}${s ? `<span class="src">　${s.life} 血</span>` : ""}<span class="sep">|</span>${dropCell(s?.d)}</div>`; }).join("")}
      ${Object.keys(cols).length ? `<h3>首次可得的装备</h3><div class="cols">${GEAR_COLS.filter(([c]) => cols[c]).map(([c, t]) =>
        `<div><h3>${t}</h3><ul>${cols[c].map(g => groupHtml(g, n)).join("")}</ul></div>`).join("")}</div>` : ""}
      ${fresh.length ? `<h3>敌人</h3><table><thead><tr><th>怪物</th><th>区域</th><th class="num">血</th><th class="num">防</th><th class="num">接触伤害</th><th>掉落</th></tr></thead><tbody>
        ${fresh.map(([m, s]) => `<tr><td>${mon(m)}</td><td>${monsterRegions(m).filter(c => codes.has(c)).map(regionName).join("、")}</td>
          <td class="num">${s.life}</td><td class="num">${s.defense}</td><td class="num">${s.main}</td><td>${dropCell(s.d)}</td></tr>`).join("")}</tbody></table>` : ""}
      ${older.length ? `<p><span class="muted">沿用的怪（血 / 伤害）：</span>${older.map(([m, s]) => `${go("monster", m.id, monsterName(m.id))} <span class="src">${s.life}/${s.main}</span>`).join("　")}</p>` : ""}
    </section>`;
  }

  function viewStages() {
    const ns = Array.from({ length: MAX }, (_, i) => i + 1);
    return `<nav class="jump">${ns.map(n => `<a href="#stage-${n}">${esc(stageLabel(n))}</a>`).join("")}</nav>${ns.map(stageSection).join("")}`;
  }

  // =====================================================================
  // Boss
  // =====================================================================
  function dropsTable(dr, regions = []) {
    const rows = [];
    for (const e of dr?.items || []) {
      if (e.pool) {
        const pools = latest(W.pools) || {};
        const has = regions.filter(c => pools[e.pool]?.[c]);
        if (has.length) rows.push([chance(e), `死在${has.map(c => go("region", c, regionName(c))).join("、")}时从该区域${e.pool === "weapons" ? "武器" : "饰品"}池抽一件`]);
        continue;
      }
      const what = e.item ? chip(e.item, qty(e)) : (e.oneOf || []).map(o => chip(o)).join("") + `<span class="src">${pickNote(e)}</span>`;
      rows.push([chance(e), what + (dropNote(e).length ? `<span class="src">${dropNote(e).join("、")}</span>` : "")]);
    }
    if (dr?.bag) rows.push(["专家以上", chip(dr.bag)]);
    if (dr?.value) rows.push(["钱币", money(dr.value)]);
    return rows.length ? `<table class="narrow"><tbody>${rows.map(([a, b]) => `<tr><td class="num">${esc(a)}</td><td>${b}</td></tr>`).join("")}</tbody></table>` : "";
  }

  function bossSection(b, stage = b.stage, first = true) {
    const d = b.def, m = monsterById[d.monster || b.id];
    const all = m ? DIFFS.map(([k]) => stats(m, stage, k)) : [];
    const where = d.room ? `${regionName(d.region)} · ${d.room}` : [].concat(d.region || []).filter(Boolean).map(regionName).join("、");
    const pw = d.pillar && [].concat(d.pillar.when?.boss || []).map(id => bossById[id] ? bossName(bossById[id]) : id);
    const ww = [].concat(d.when || []).flatMap(c => [].concat(c?.boss || [])).map(id => bossById[id] ? bossName(bossById[id]) : id);
    const how = d.summonItem && d.mode !== "roam" ? `${esc(`${ww.length ? `打败${ww.join("、")}后` : ""}进 Boss 房开战；可在此房间用`)}${chip(d.summonItem)}${esc("重新挑战")}`
      : d.summonItem ? `${chip(d.summonItem)}召唤${d.follow ? `，换房间后 ${d.follow} 秒追来` : ""}`
      : d.pillar ? esc(`${pw.length ? `打败${pw.join("、")}后出现，` : ""}进房即开战`)
      : d.ritual ? esc(`${d.ritual.when?.flag ? `剧情标记 ${d.ritual.when.flag} 之后，` : ""}Boss 房出现信徒仪式，惊动并打倒全部信徒后现身`) : esc(d.trigger === "enter" ? "进房即开战" : d.trigger === "custom" ? "剧情触发" : d.trigger);
    const pil = d.pillar ? `<dt>护盾</dt><dd>${esc(`杀 ${d.pillar.shield?.classic ?? 30} 只专属怪（专家以上 ${d.pillar.shield?.expert ?? 40}）后才能打本体；Boss 房与相邻房间只刷专属怪，同场至多 ${d.pillar.max ?? 5} 只`)}</dd>
        <dt>专属怪</dt><dd>${(d.pillar.spawns || []).map(s => monsterById[s.id] ? mon(monsterById[s.id]) : esc(s.id)).join("")}</dd>` : "";
    const after = [d.capAfter ? (d.capAfter === "max" ? "业力上限加满" : `业力上限升到 ${d.capAfter}`) : "", d.noRespawn ? "不重生" : `${S.bossRespawnCycles} 个周期后重生`,
      d.milestone ? "死亡也不回退" : ""].filter(Boolean).join("，");
    const body = (m && latest(m.byStage)?.body) || {};
    const moves = b.moves?.length ? b.moves : [body.from === "terra" ? `泰拉原版 AI（aiStyle ${body.aiStyle}）` : `雨世界原版行为（${body.from || "?"}）`];
    const keys = all[0] ? Object.keys(all[0].damage) : [];
    return `<section id="boss-${esc(b.id)}${first ? "" : "-" + stage}"><h2>${monIcon(m)} ${esc(bossName(b))}${first ? "" : " · " + esc(stageShort(stage))}</h2>
      <dl class="kv"><dt>类型</dt><dd>${d.kind === "main" ? "主线" : "小 Boss"} · ${esc(stageShort(stage))}${where ? " · " + esc(where) : ""}</dd>
        <dt>触发</dt><dd>${how}</dd>${pil}<dt>打败后</dt><dd>${esc(after)}</dd></dl>
      ${all[0] ? `<table class="narrow"><thead><tr><th></th>${DIFFS.map(([, t]) => `<th class="num">${t}</th>`).join("")}</tr></thead><tbody>
        <tr><td>血量</td>${all.map(s => `<td class="num">${s.life}</td>`).join("")}</tr>
        <tr><td>防御</td>${all.map(s => `<td class="num">${s.defense}</td>`).join("")}</tr>
        ${keys.map(k => `<tr><td>伤害 ${esc(k)}</td>${all.map(s => `<td class="num">${s.damage[k]}</td>`).join("")}</tr>`).join("")}</tbody></table>` : ""}
      <h3>招式</h3><div class="notes">${moves.map(l => `<p>${esc(l)}</p>`).join("")}</div>
      ${all[0] && dropsTable(all[0].d.drops) ? `<h3>掉落</h3>${dropsTable(all[0].d.drops)}` : ""}
    </section>`;
  }

  const viewBosses = () => W.bosses.filter(bossOk).sort((a, b) => a.stage - b.stage || (a.def.kind === "main" ? -1 : 1)).map(b =>
    Object.entries(b.byStage || { [b.stage]: b.def }).filter(([, d]) => !d.disabled)
      .map(([n, d], i) => bossSection({ ...b, def: d }, +n, i === 0)).join("")).join("");

  // =====================================================================
  // 查找
  // =====================================================================
  function entries(q) {
    const hit = (...xs) => xs.some(x => String(x ?? "").toLowerCase().includes(q));
    const out = [];
    for (const r of W.regions) if (regionOk(r.code) && hit(regionName(r.code), r.en, r.code))
      out.push({ kind: "region", id: r.code, t: regionName(r.code), k: "区域", m: stageShort(r.tier) + " 开放" });
    for (const x of W.npcs) if (x.kind !== "shop" && hit(npcName(x.id), x.en, x.id))
      out.push({ kind: "npc", id: x.id, ic: x.icon ? `<img class="ico" src="${x.icon}" alt="">` : "", t: npcName(x.id), k: "NPC", m: x.moveIn ? stageShort(x.moveIn) + " 入住" : "不入住" });
    for (const m of W.monsters) if (!m.boss && monsterOk(m) && hit(monsterName(m.id), m.en, m.id))
      out.push({ kind: "monster", id: m.id, ic: monIcon(m), t: monsterName(m.id), k: "怪物", m: stageShort((latest(m.byStage) || {}).stage || 1) + " 出场" });
    for (const id of Object.keys(W.items).map(Number)) {
      const it = item(id);
      if (canGet(id) && hit(itemName(id), it.en, it.k))
        out.push({ kind: "item", id, ic: icon(id).replace("<img ", '<img class="ico" '), t: itemName(id), k: CAT[it.cat] || "物品", m: itemStage(id) < Infinity ? stageShort(itemStage(id)) + " 起" : "" });
    }
    return out;
  }

  function detailItem(id) {
    // 来源按类别合并，同类内按阶段分段；拿不到的来源不列
    const kinds = {};
    for (const s of sources[id] || []) {
      const st = srcStage(s);
      if (s.recipe || st === Infinity) continue;
      ((kinds[s.kind] ||= {})[st] ||= []).push(s);
    }
    const src = Object.entries(kinds).map(([k, stages]) => [Math.min(...Object.keys(stages).map(Number)), k, Object.entries(stages).sort((a, b) => a[0] - b[0])
      .map(([st, l]) => [...new Map(l.map(s => [s.text, s])).values()].map(s => s.go ? go(s.go[0], s.go[1], s.text) : esc(s.text)).join("、") + `<span class="src">（${esc(stageShort(+st))}）</span>`).join("；")])
      .sort((a, b) => a[0] - b[0]);
    const made = recipesOf[id] || [], uses = [...new Set(usedIn[id] || [])].filter(canGet);
    const crate = W.crates.crates?.[id];
    const inside = [];
    if (crate) walkCrate(crate.loop || [], x => inside.push(x));
    const it = item(id);
    const stat = [it.damage && `伤害 ${it.damage}`, it.defense && `防御 ${it.defense}`, it.pick && `镐力 ${it.pick}%`, it.axe && `斧力 ${it.axe * 5}%`, it.hammer && `锤力 ${it.hammer}%`,
      it.value && `价值 ${money(it.value)}`].filter(Boolean).join(" · ");
    const h = W.hooks?.[id];
    const hookLine = h ? [`射程 ${Math.round(h.reach / 16)} 格`, h.pull && `拉力 ${h.pull}`, h.maxLatched && `可挂 ${h.maxLatched}`].filter(Boolean).join(" · ") : "";
    return `${stat ? `<p>${esc(stat)}</p>` : ""}${hookLine ? `<p>抓钩：${esc(hookLine)}</p>` : ""}
      ${src.length ? `<table><tbody>${src.map(([, k, html]) => `<tr><td style="width:5em">${esc(k)}</td><td>${html}</td></tr>`).join("")}</tbody></table>` : ""}
      ${made.length ? `<h3>合成</h3>${made.map(r => `<div>${esc(stationName(r.tile))}：${r.req.map(q => typeof q === "number" ? chip(q) : `<span class="it">${esc(q)}</span>`).join("")}</div>`).join("")}` : ""}
      ${inside.length ? `<h3>开出</h3><div>${[...new Set(inside)].map(x => chip(x)).join("")}</div>` : ""}
      ${uses.length ? `<h3>用于合成</h3><div>${uses.map(x => chip(x)).join("")}</div>` : ""}`;
  }

  function detailMonster(id) {
    const m = monsterById[id], d = latest(m.byStage) || {}, first = d.stage || 1, regs = monsterRegions(m);
    const ns = Array.from({ length: MAX - first + 1 }, (_, i) => first + i);
    return `${m.intro ? `<p>${esc(m.intro)}</p>` : ""}
      ${regs.length ? `<p>出现在：${regs.map(c => go("region", c, regionName(c))).join("、")}${lineageFrom[id] ? `；${stageShort(lineageFrom[id])}起可由血统演化出现` : ""}</p>` : ""}
      <table class="narrow"><thead><tr><th></th><th class="num">血</th><th class="num">防</th><th class="num">接触伤害</th></tr></thead><tbody>
        ${ns.map(n => { const s = stats(m, n); return `<tr><td>${esc(stageShort(n))}</td><td class="num">${s.life}</td><td class="num">${s.defense}</td><td class="num">${s.main}</td></tr>`; }).join("")}</tbody></table>
      ${dropsTable(d.drops, regs)}`;
  }

  function detailNpc(id) {
    const x = npcById[id];
    const stages = Object.keys(x.shops).map(Number).sort((a, b) => a - b);
    let prev = new Set();
    const shop = stages.map(n => {
      const list = (x.shops[n] || []).filter(e => e.item && canGet(e.item)), fresh = list.filter(e => !prev.has(e.item));
      prev = new Set(list.map(e => e.item));
      return fresh.length ? `<tr><td>${esc(stageShort(Math.max(n, x.moveIn || 1)))}</td><td>${fresh.map(e => chip(e.item, money(e.price))).join("")}</td></tr>` : "";
    }).join("");
    return `${(x.buttons || []).length ? `<p>${x.buttons.map(b => BUTTON[b] || b).join("、")}</p>` : ""}${shop ? `<table><tbody>${shop}</tbody></table>` : ""}`;
  }

  function detailRegion(code) {
    const r = regionByCode[code], d = at(r.byStage, r.tier) || {}, fish = r.fishing || {};
    const total = (d.ores || []).reduce((s, o) => s + (o.weight || 0), 0);
    const ores = (d.ores || []).flatMap(o => (o.oreItem || []).map(id => chip(id, pct(o.weight, total)))).join("");
    const later = Object.entries(r.byStage).map(([n, x]) => [+n, x]).filter(([n]) => n > r.tier).map(([n, x]) => {
      const had = new Set((at(r.byStage, n - 1)?.ores || []).map(o => String(o.tile)));
      const add = (x.ores || []).filter(o => !had.has(String(o.tile))).flatMap(o => o.oreItem || []);
      return add.length ? `<div>${esc(stageShort(n))}起：${add.map(id => chip(id)).join("")}</div>` : "";
    }).join("");
    const bosses = W.bosses.filter(b => !b.def.disabled && bossOk(b) && [].concat(b.def.region || []).includes(code));
    const mons = regionMonsters(code, MAX);
    const pools = latest(W.pools) || {};
    // 有肉前组或 useShared 的区域，其困难组并入公共池。
    const poolRows = Object.entries(pools).filter(([, v]) => v && typeof v === "object" && v[code]).flatMap(([name, v]) => Object.entries({ ...v[code],
      ...((v[code].early || v[code].useShared) && v.shared?.hard ? { hard: Object.fromEntries([...new Set([...Object.keys(v[code].hard || {}), ...Object.keys(v.shared.hard)])].map(c => [c, [...(v[code].hard?.[c] || []), ...(v.shared.hard[c] || [])]])) } : {}) }).filter(([grp]) => grp !== "useShared").map(([grp, cls]) =>
      `<tr><td>${name === "weapons" ? "武器池" : "饰品池"}${grp === "hard" ? "（困难）" : ""}${whenText(cls?.when)}</td><td>${Object.entries(cls || {}).filter(([c]) => c !== "when").flatMap(([, ids]) => ids).map(id => chip(id)).join("")}</td></tr>`)).join("");
    const drops = (at(r.byStage, MAX)?.drops || []).map(e => `<tr><td>区域掉落${whenText(e.when)}</td><td>${chip(e.item, esc(e.chance || "1"))}</td></tr>`).join("");
    const kv = [["业力门", r.gates.map(g => `${go("region", g.to, regionName(g.to))} 要业力 ${g.need}`).join("、")],
      ["生命水晶", d.lifeCrystals], ["晶塔", (d.pylons || []).length || ""],
      ["钓鱼", fish.noFishing ? "不能钓鱼" : fish.junkOnly ? "只钓到垃圾" : (fish.zones || []).map(z => ZONE[z] || z).join("、") || "普通"],
      ["Boss", bosses.map(b => go("boss", b.id, bossName(b))).join("、")], ["矿", ores + (d.oreVeinChance < 1 ? `（矿脉密度 ${Math.round(d.oreVeinChance * 100)}%）` : "") + later], ["怪物", mons.map(mon).join("")]].filter(([, v]) => v);
    return `<dl class="kv">${kv.map(([k, v]) => `<dt>${k}</dt><dd>${v}</dd>`).join("")}</dl>${poolRows || drops ? `<table><tbody>${poolRows}${drops}</tbody></table>` : ""}`;
  }

  const DETAILS = { item: x => detailItem(+x), monster: detailMonster, npc: detailNpc, region: detailRegion };
  const LIMIT = 200;
  function viewFind() {
    const q = state.q.trim().toLowerCase();
    // 不输入时列出区域与 NPC
    const list = q ? entries(q) : entries("").filter(e => e.kind === "region" || e.kind === "npc");
    const row = e => { const key = `s:${e.kind}:${e.id}`, open = state.open.has(key);
      return `<div class="row" data-tog="${esc(key)}">${e.ic || ""}<span class="kind">${esc(e.k)}</span><b>${esc(e.t)}</b><span class="src">${esc(e.m)}</span></div>
        ${open ? `<div class="detail">${DETAILS[e.kind](e.id)}</div>` : ""}`; };
    return `<div class="rows">${list.slice(0, LIMIT).map(row).join("")}</div>
      ${list.length > LIMIT ? `<p class="muted">还有 ${list.length - LIMIT} 条，请输入更多字。</p>` : ""}`;
  }

  // =====================================================================
  // 渲染与事件
  // =====================================================================
  const VIEWS = { stages: ["阶段表", viewStages], bosses: ["Boss", viewBosses], find: ["查找", viewFind] };
  if (!VIEWS[state.view]) state.view = "stages";
  function render(keepScroll) {
    $("#tabs").innerHTML = Object.entries(VIEWS).map(([k, [t]]) => `<button class="${state.view === k ? "on" : ""}" data-set="view" data-v="${k}">${t}</button>`).join("");
    $("#diff").innerHTML = seg("diff", DIFFS, state.diff);
    $("#msc").innerHTML = seg("msc", [[true, "含 MSC"], [false, "不含 MSC"]], state.msc);
    const y = window.scrollY;
    $("#main").innerHTML = VIEWS[state.view][1]();
    window.scrollTo(0, keepScroll ? y : 0);
  }
  function setView(v) { state.view = v; store.set("view", v); }

  // 跳到条目：Boss 去 Boss 页的那一节，其余在查找页按名字搜出并展开
  function goTo(kind, id) {
    if (kind === "boss") { setView("bosses"); render(); document.getElementById("boss-" + id)?.scrollIntoView(); return; }
    const name = kind === "item" ? itemName(+id) : kind === "monster" ? monsterName(id) : kind === "npc" ? npcName(id) : regionName(id);
    state.q = name; $("#search").value = name;
    state.open.add(`s:${kind}:${id}`);
    setView("find"); render();
  }

  document.addEventListener("click", e => {
    const t = e.target.closest("[data-set],[data-go],[data-tog]");
    if (!t) return;
    if (t.dataset.set === "view") { setView(t.dataset.v); render(); }
    else if (t.dataset.set === "diff") { state.diff = t.dataset.v; store.set("diff", state.diff); render(true); }
    else if (t.dataset.set === "msc") { state.msc = t.dataset.v === "true"; store.set("msc", state.msc); rebuild(); render(true); }
    else if (t.dataset.go) { e.stopPropagation(); goTo(t.dataset.go, t.dataset.id); }
    else if (t.dataset.tog) { const k = t.dataset.tog; state.open.has(k) ? state.open.delete(k) : state.open.add(k); render(true); }
  });
  let timer;
  $("#search").addEventListener("input", e => {
    clearTimeout(timer);
    timer = setTimeout(() => { state.q = e.target.value; if (state.view !== "find") setView("find"); render(); }, 120);
  });
  document.addEventListener("keydown", e => {
    if (e.key === "/" && document.activeElement !== $("#search")) { e.preventDefault(); $("#search").focus(); }
  });

  function rebuild() {
    for (const k in sources) delete sources[k];
    for (const k in stageOf) delete stageOf[k];
    buildSources();
    solveStages();
  }
  rebuild();
  const M = W.meta, warns = [];
  if (!M.terraria) warns.push("没找到泰拉安装：物品名与图标缺失（可设 RWTERRARIA_DIR）。");
  if (!M.vanilla) warns.push("没有原版导出：先用 mod 进一次游戏。");
  if (!M.rainWorld) warns.push("没读到雨世界目录：原生怪物与区域名缺失。");
  if (W.recipes.source === "none") warns.push("还没有配方数据：运行 scripts/wiki.ps1 -Recipes。");
  $("#banner").innerHTML = warns.map(w => `<div class="banner">${esc(w)}</div>`).join("");
  render();
})();
