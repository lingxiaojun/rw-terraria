// 内容百科前端：只读 data.js（window.WIKI，由 tools/ContentWiki 生成），一页里按区域列出生物与矿产，下面一张物品表，点任意条目就地展开细节。
(() => {
  "use strict";
  const W = window.WIKI;
  const $ = s => document.querySelector(s);
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const store = { get(k, d) { try { const v = localStorage.getItem("rwwiki." + k); return v == null ? d : JSON.parse(v); } catch { return d; } },
                  set(k, v) { try { localStorage.setItem("rwwiki." + k, JSON.stringify(v)); } catch {} } };

  const S = W.settings;
  const DIFFS = [["classic", "经典"], ["expert", "专家"], ["master", "大师"]];
  const state = { diff: store.get("diff", "master"), msc: store.get("msc", true), q: "", open: new Set() };

  const by = (list, k = "id") => Object.fromEntries(list.map(x => [x[k], x]));
  const regionByCode = by(W.regions, "code"), monsterById = by(W.monsters), bossById = by(W.bosses), npcById = by(W.npcs);
  const regionMsc = Object.fromEntries(W.regions.map(r => [r.code, !!r.msc]));
  const regionOk = c => state.msc || !regionMsc[c];
  const regionName = c => regionByCode[c]?.zh || regionByCode[c]?.en || c;
  const monsterName = id => monsterById[id]?.zh || monsterById[id]?.en || id;
  const npcName = id => npcById[id]?.zh || npcById[id]?.en || id;
  const bossName = b => b.zh || b.id;

  const CAT = { melee: "近战", ranged: "远程", magic: "魔法", summon: "召唤", armor: "盔甲", accessory: "饰品", tool: "工具", mount: "坐骑",
    ammo: "弹药", potion: "药水", placeable: "可放置", material: "材料", vanity: "时装", rw: "雨世界", other: "其他" };
  const ZONE = { ocean: "海洋", jungle: "丛林", snow: "雪原" };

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
    return q + ex;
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

  const pickNote = e => (e.pick || 1) > 1 ? `${e.oneOf.length} 选 ${e.pick}` : "多选一";

  const sources = {};
  const addSrc = (id, s) => { if (typeof id === "number" && id > 0) (sources[id] ||= []).push(s); };
  function walkCrate(list, fn) {
    for (const e of list || []) {
      if (!e || typeof e !== "object") continue;
      for (const id of e.items || []) fn(id);
      if (e.rare) for (const id of e.rare.items || []) fn(id);
      walkCrate(e.then, fn);
    }
  }
  function buildSources() {
    for (const m of W.monsters) {
      if (!monsterOk(m)) continue;
      const dr = m.def.drops;
      if (!dr) continue;
      const boss = m.boss && bossById[m.boss];
      if (boss?.def.disabled) continue;
      const go = boss ? ["boss", boss.id] : ["monster", m.id];
      const kind = boss ? "Boss" : "掉落", nm = monsterName(m.id);
      for (const e of dr.items || []) {
        if (e.item) addSrc(e.item, { kind, text: `${nm} ${chance(e)}${qty(e) ? " " + qty(e) : ""}`, go });
        for (const o of e.oneOf || []) addSrc(o, { kind, text: `${nm} ${chance(e)}（${pickNote(e)}）`, go });
      }
      if (dr.bag) addSrc(dr.bag, { kind, text: `${nm}（专家以上）`, go });
      if (dr.potion) addSrc(dr.potion, { kind, text: `${nm}（治疗药水）`, go });
    }
    for (const n of W.npcs)
      for (const e of n.shop) if (e.item) addSrc(e.item, { kind: "商店", text: `${npcName(n.id)} ${money(e.price)}${n.afterPebbles ? "（卵石之后）" : ""}` });
    for (const [id, spots] of Object.entries(W.fishing.reach || {}))
      addSrc(+id, { kind: "钓鱼", text: "钓鱼：" + spots.map(regionName).join("、") });
    for (const [cid, c] of Object.entries(W.crates.crates || {}))
      walkCrate((c.loop || c.items || []).concat(c.after || []), id => addSrc(id, { kind: "匣子", text: itemName(+cid), go: ["item", +cid] }));
    for (const d of S.hive?.drops || []) addSrc(d.item, { kind: "蜂巢", text: "打破蜂巢" });
    // 同 mod 的 ItemSources，改那边要同步改这里
    addSrc(3, { kind: "挖掘", text: "挖岩石" });
    addSrc(9, { kind: "挖掘", text: "砍杆子" });
    addSrc(109, { kind: "掉落", text: "雨世界生物 1/12" });
    for (const id of [71, 72, 73, 74, 58, 184]) addSrc(id, { kind: "掉落", text: "怪物通用掉落" });
    for (const id of Object.keys(W.items).map(Number)) if (id >= 100000 && item(id).world) addSrc(id, { kind: "雨世界", text: "雨世界实物" });
    if (S.meteorite) addSrc(116, { kind: "陨石", text: "陨石坠落" });
    for (const r of W.regions) {
      if (!regionOk(r.code)) continue;
      const d = r.def, go = ["region", r.code];
      for (const o of d.ores || []) for (const id of o.oreItem || []) addSrc(id, { kind: "矿", text: regionName(r.code), go });
      if (d.lifeCrystals) addSrc(29, { kind: "地图", text: regionName(r.code), go });
      if (d.cobwebs) addSrc(150, { kind: "地图", text: regionName(r.code) + "的蛛网", go });
      if (d.starfall) addSrc(75, { kind: "地图", text: regionName(r.code) + "的落星", go });
    }
    for (const r of W.recipes.kept || []) addSrc(r.item, { kind: "合成", text: stationName(r.tile), recipe: r });
  }

  function stats(m, diff = state.diff) {
    const d = m.def, D = S.difficulty?.[diff] || {};
    const scale = stat => D[stat] ?? 1;
    const lo = v => Array.isArray(v) ? v[0] : (v ?? 0);
    const dmg = Object.fromEntries(Object.entries(d.damage || {}).filter(([k]) => !k.startsWith("_")).map(([k, v]) => [k, lo(v)]));
    const life = Math.max(1, Math.round(lo(d.life ?? 50) * scale("life")));
    const defense = d.defense ?? 0;
    const damage = {};
    for (const [key, v] of Object.entries(dmg)) damage[key] = Math.round(v * scale("damage"));
    const main = damage.default ?? Math.max(0, ...Object.values(damage));
    return { d, life, defense, damage, main };
  }
  const harmless = m => { const s = stats(m); return !s || !(s.main > 0) || s.d.critter; };
  function monsterRegions(m) {
    const d = m.def, set = new Set();
    for (const a of d.appear || []) for (const r of a.regions || []) set.add(r);
    for (const s of d.spawn || []) for (const r of s.regions || []) set.add(r);
    for (const r of W.regions) if (r.rwSpawns.some(s => s.type === m.id && s.dens)) set.add(r.code);
    if (m.boss) for (const r of [].concat(bossById[m.boss]?.def.region || [])) if (r) set.add(r);
    return [...set];
  }
  const regionMonsters = code => W.monsters.filter(m => !m.boss && !harmless(m) && monsterRegions(m).includes(code));
  const monsterMsc = m => { const rs = monsterRegions(m); return rs.length > 0 && rs.every(c => regionMsc[c]); };
  const bossMsc = b => { const rs = [].concat(b.def.region || []); return rs.length > 0 && rs.every(c => regionMsc[c]); };
  const monsterOk = m => state.msc || !monsterMsc(m);
  const bossOk = b => state.msc || !bossMsc(b);

  const go = (kind, id, text) => `<a data-go="${kind}" data-id="${esc(id)}">${esc(text)}</a>`;
  const seg = (key, opts, cur) => `<span class="seg">${opts.map(([v, t]) => `<button class="${cur === v ? "on" : ""}" data-set="${key}" data-v="${esc(v)}">${esc(t)}</button>`).join("")}</span>`;
  const monIcon = m => m?.icon ? `<img class="ico" src="${esc(m.icon)}" alt="">` : "";
  const hitName = (...xs) => { const q = state.q.trim().toLowerCase(); return !q || xs.some(x => String(x ?? "").toLowerCase().includes(q)); };

  function srcText(id) {
    const u = [...new Set((sources[id] || []).map(s => s.text))];
    return u.slice(0, 2).join("、") + (u.length > 2 ? " 等" : "");
  }

  function dropsTable(dr) {
    const rows = [];
    for (const e of dr?.items || []) {
      const what = e.item ? chip(e.item, qty(e)) : (e.oneOf || []).map(o => chip(o)).join("") + `<span class="src">${pickNote(e)}</span>`;
      rows.push([chance(e), what]);
    }
    if (dr?.bag) rows.push(["专家以上", chip(dr.bag)]);
    if (dr?.value) rows.push(["钱币", money(dr.value)]);
    return rows.length ? `<table class="narrow"><tbody>${rows.map(([a, b]) => `<tr><td class="num">${esc(a)}</td><td>${b}</td></tr>`).join("")}</tbody></table>` : "";
  }

  function detailItem(id) {
    const kinds = {};
    for (const s of sources[id] || []) if (!s.recipe) (kinds[s.kind] ||= []).push(s);
    const src = Object.entries(kinds).map(([k, l]) => [k, [...new Map(l.map(s => [s.text, s])).values()].map(s => s.go ? go(s.go[0], s.go[1], s.text) : esc(s.text)).join("、")]);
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
      ${src.length ? `<table><tbody>${src.map(([k, html]) => `<tr><td style="width:5em">${esc(k)}</td><td>${html}</td></tr>`).join("")}</tbody></table>` : ""}
      ${made.length ? `<h3>合成</h3>${made.map(r => `<div>${esc(stationName(r.tile))}：${r.req.map(q => typeof q === "number" ? chip(q) : `<span class="it">${esc(q)}</span>`).join("")}</div>`).join("")}` : ""}
      ${inside.length ? `<h3>开出</h3><div>${[...new Set(inside)].map(x => chip(x)).join("")}</div>` : ""}
      ${uses.length ? `<h3>用于合成</h3><div>${uses.map(x => chip(x)).join("")}</div>` : ""}`;
  }

  function detailMonster(id) {
    const m = monsterById[id], s = stats(m), regs = monsterRegions(m).filter(regionOk);
    return `${m.intro ? `<p>${esc(m.intro)}</p>` : ""}
      ${regs.length ? `<p>出现在：${regs.map(c => go("region", c, regionName(c))).join("、")}</p>` : ""}
      <table class="narrow"><thead><tr><th class="num">血</th><th class="num">防</th><th class="num">接触伤害</th></tr></thead><tbody>
        <tr><td class="num">${s.life}</td><td class="num">${s.defense}</td><td class="num">${s.main}</td></tr></tbody></table>
      ${dropsTable(m.def.drops)}`;
  }

  const chipTog = (key, ic, name, cls = "") => `<span class="it ${cls}" data-tog="${esc(key)}">${ic}<span class="n">${esc(name)}</span></span>`;

  function regionBlock(r) {
    const code = r.code, d = r.def, fish = r.fishing || {};
    const meta = [];
    if (d.lifeCrystals) meta.push(`生命水晶 ${d.lifeCrystals}`);
    if ((d.pylons || []).length) meta.push(`晶塔 ${d.pylons.length}`);
    if (!fish.noFishing) meta.push(fish.junkOnly ? "钓鱼：只垃圾" : `钓鱼：${(fish.zones || []).map(z => ZONE[z] || z).join("、") || "普通"}`);

    const bosses = W.bosses.filter(b => !b.def.disabled && bossOk(b) && [].concat(b.def.region || []).includes(code) && hitName(bossName(b), b.id));
    const mons = regionMonsters(code).filter(m => monsterOk(m) && hitName(monsterName(m.id), m.en, m.id));
    const total = (d.ores || []).reduce((s, o) => s + (o.weight || 0), 0);
    const ores = (d.ores || []).flatMap(o => (o.oreItem || []).map(id => ({ id, pc: pct(o.weight, total) }))).filter(o => hitName(itemName(o.id), item(o.id).en));

    if (state.q.trim() && !bosses.length && !mons.length && !ores.length) return "";

    const entry = (key, ic, name, cls, detail) => chipTog(key, ic, name, cls) +
      (state.open.has(key) ? `<div class="detail" id="d-${esc(key)}">${detail()}</div>` : "");
    const creatures = [
      ...bosses.map(b => entry(`b:${code}:${b.id}`, monIcon(monsterById[b.id]), bossName(b), "boss", () => detailMonster(b.id))),
      ...mons.map(m => entry(`c:${code}:${m.id}`, monIcon(m), monsterName(m.id), "", () => detailMonster(m.id))),
    ].join("");

    return `<section class="block" id="r-${esc(code)}">
      <h2>${esc(regionName(code))}${meta.length ? ` <span class="meta">${esc(meta.join(" · "))}</span>` : ""}</h2>
      ${creatures ? `<div class="field"><span class="label">生物</span><span class="chips">${creatures}</span></div>` : ""}
      ${ores.length ? `<div class="field"><span class="label">矿物</span><span class="chips">${ores.map(o => chip(o.id, o.pc)).join("")}</span></div>` : ""}
    </section>`;
  }

  const CAT_ORDER = ["melee", "ranged", "magic", "summon", "armor", "accessory", "tool", "ammo", "potion", "mount", "placeable", "material", "vanity", "rw", "other"];
  const catOrder = c => { const i = CAT_ORDER.indexOf(c); return i < 0 ? CAT_ORDER.length : i; };

  function itemsTable() {
    const ids = Object.keys(W.items).map(Number)
      .filter(id => canGet(id) && sources[id] && hitName(itemName(id), item(id).en, item(id).k))
      .sort((a, b) => catOrder(item(a).cat) - catOrder(item(b).cat) || (item(a).value || 0) - (item(b).value || 0) || a - b);
    const row = id => {
      const open = state.open.has(`i:${id}`);
      return `<tr class="irow" id="i-${id}" data-tog="i:${id}"><td>${icon(id)}<span class="n">${esc(itemName(id))}</span></td><td>${esc(CAT[item(id).cat] || "")}</td><td class="src">${esc(srcText(id))}</td></tr>
        ${open ? `<tr class="idetail"><td colspan="3">${detailItem(id)}</td></tr>` : ""}`;
    };
    return `<table class="items"><thead><tr><th>物品</th><th>类别</th><th>获取来源</th></tr></thead><tbody>${ids.map(row).join("")}</tbody></table>`;
  }

  function render(keepScroll) {
    $("#diff").innerHTML = seg("diff", DIFFS, state.diff);
    $("#msc").innerHTML = seg("msc", [[true, "含 MSC"], [false, "不含 MSC"]], state.msc);
    const y = window.scrollY;
    const regions = W.regions.filter(r => (r.zh || r.en) && regionOk(r.code));
    $("#main").innerHTML = regions.map(regionBlock).join("") + `<h2>物品</h2>` + itemsTable();
    window.scrollTo(0, keepScroll ? y : 0);
  }

  function goTo(kind, id) {
    if (kind === "item") { state.open.add(`i:${id}`); render(); document.getElementById(`i-${id}`)?.scrollIntoView({ block: "center" }); return; }
    if (kind === "region") { render(); document.getElementById(`r-${id}`)?.scrollIntoView(); return; }
    if (kind === "monster") { const code = monsterRegions(monsterById[id]).find(regionOk); if (!code) return; const k = `c:${code}:${id}`; state.open.add(k); render(); document.getElementById("d-" + k)?.scrollIntoView(); return; }
    if (kind === "boss") { const b = bossById[id]; const code = [].concat(b?.def.region || []).find(regionOk); if (!code) return; const k = `b:${code}:${id}`; state.open.add(k); render(); document.getElementById("d-" + k)?.scrollIntoView(); }
  }

  document.addEventListener("click", e => {
    const t = e.target.closest("[data-set],[data-go],[data-tog]");
    if (!t) return;
    if (t.dataset.set === "diff") { state.diff = t.dataset.v; store.set("diff", state.diff); render(true); }
    else if (t.dataset.set === "msc") { state.msc = t.dataset.v === "true"; store.set("msc", state.msc); rebuild(); render(true); }
    else if (t.dataset.go) { e.stopPropagation(); goTo(t.dataset.go, t.dataset.id); }
    else if (t.dataset.tog) { const k = t.dataset.tog; state.open.has(k) ? state.open.delete(k) : state.open.add(k); render(true); }
  });
  let timer;
  $("#search").addEventListener("input", e => {
    clearTimeout(timer);
    timer = setTimeout(() => { state.q = e.target.value; render(); }, 120);
  });
  document.addEventListener("keydown", e => {
    if (e.key === "/" && document.activeElement !== $("#search")) { e.preventDefault(); $("#search").focus(); }
  });

  function rebuild() {
    for (const k in sources) delete sources[k];
    buildSources();
  }
  rebuild();
  const M = W.meta, warns = [];
  if (!M.terraria) warns.push("没找到泰拉安装：物品名与图标缺失（可设 RWTERRARIA_DIR）。");
  if (!M.vanilla) warns.push("没有原版导出：先用 mod 进一次游戏。");
  if (!M.rainWorld) warns.push("没读到雨世界目录：原生怪物与区域名缺失。");
  if (W.recipes.source === "none") warns.push("还没有配方数据：运行 tools/wiki.ps1 -Recipes。");
  $("#banner").innerHTML = warns.map(w => `<div class="banner">${esc(w)}</div>`).join("");
  render();
})();
