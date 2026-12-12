import ts from "typescript";
import { parseTemplate } from "@angular/compiler";
import type { Context } from "./extract.ts";
import type { AngularComponent } from "./angular.ts";
import { translocoScopes } from "./menu.ts";
import { reactComponents } from "./fields.ts";

/**
 * D676: pages inside one address. A screen whose one address (`/settings`) shows one of several pages, picked by the part
 * after `#` or by a query value (`/settings#account`, `/settings?tab=account`): an `address-page` fact for each branch that
 * picks one, on the template (Angular) or component (React). Two conditions, both by code (the owner's pick, 2026-12-11):
 *
 * 1. The value branched on is proven to come from the address. Angular: a component member assigned from `X.fragment`,
 *    `X.queryParamMap` or `X.queryParams` (X not `this` itself: the route, or its `snapshot`), in the assignment itself or in
 *    a callback handed to a call on one of them (`this.route.fragment.pipe(tap(f => this.tab = f))`). React: a variable from
 *    `useSearchParams()`'s `.get('k')`, `useLocation()`'s `hash`, `location.hash`, or `new URLSearchParams(… .search).get('k')`.
 * 2. It branches on that value: Angular `@switch`/`@case`, `[ngSwitch]`/`*ngSwitchCase`, `@if`/`*ngIf` comparing it with `===`
 *    or `==`; React `v === V && <C/>`, `v === V ? <C/> : …`, `if (v === V)`, `switch (v) { case V: … }`.
 *
 * A case value is a string, or an enum or constant object's member read to its string (`SettingsTabId.Account` →
 * `account`); otherwise it is kept as written, `resolved` empty. Data: `via` (`fragment` or `query`), `param` (the query
 * name), `subject` (the value as written), `value`, `code` (the case as written), `resolved`, `label` (title keys,
 * `|`-joined: the value under the template's transloco prefix, then the value), `endLine` (the branch's last line), and
 * `renders` (the components drawn inside the branch, ids one per line: an id holds `|` itself). A value read some other way, or a branch on a value
 * not from the address (a view toggle), gives no fact: that screen's controls simply get no page.
 */
export function addressPageFacts(ctx: Context, sf: ts.SourceFile) {
  for (const c of ctx.angular.components.values()) if (c.cls.getSourceFile() === sf && c.template) angularPages(ctx, c);
  if (/\.(tsx|jsx|js|ts)$/.test(sf.fileName) && !sf.isDeclarationFile) reactPages(ctx, sf);
}

type Subject = { via: "fragment" | "query"; param: string };
type Obj = Record<string, unknown>;
const ctor = (o: unknown) => ((o as { constructor?: { name?: string } } | null)?.constructor?.name ?? "");
const QUERY = new Set(["queryParamMap", "queryParams"]);

/** What an expression reads from the address: `X.fragment`, `X.queryParamMap.get('k')`, `X.queryParams['k']` (X not `this`). */
function addressRead(e: ts.Node): Subject | null {
  let found: Subject | null = null;
  const visit = (n: ts.Node) => {
    if (found) return;
    if (ts.isPropertyAccessExpression(n) && n.expression.kind !== ts.SyntaxKind.ThisKeyword) {
      const name = n.name.text;
      if (name === "fragment") { found = { via: "fragment", param: "" }; return; }
      if (QUERY.has(name)) { found = { via: "query", param: queryParam(n) }; return; }
    }
    ts.forEachChild(n, visit);
  };
  visit(e);
  return found;
}

/** The query name read next to it: `.get('k')`, `['k']`, `.k`. Empty when not written there. */
function queryParam(n: ts.Node): string {
  const p = n.parent;
  if (p && ts.isPropertyAccessExpression(p) && p.expression === n) {
    if (p.name.text === "get" && ts.isCallExpression(p.parent) && literal(p.parent.arguments[0]) !== null) return literal(p.parent.arguments[0])!;
    if (!["get", "pipe", "subscribe", "has", "getAll", "keys"].includes(p.name.text)) return p.name.text;
  }
  if (p && ts.isElementAccessExpression(p) && literal(p.argumentExpression) !== null) return literal(p.argumentExpression)!;
  return "";
}

const literal = (e: ts.Node | undefined): string | null => (e && (ts.isStringLiteral(e) || ts.isNoSubstitutionTemplateLiteral(e)) ? e.text : null);

/** A `.get('k')`/`['k']` anywhere in it: the query name a callback reads off the map it is handed. */
function paramIn(e: ts.Node): string {
  let found = "";
  const visit = (n: ts.Node) => {
    if (found) return;
    if (ts.isCallExpression(n) && ts.isPropertyAccessExpression(n.expression) && n.expression.name.text === "get" && literal(n.arguments[0]) !== null) { found = literal(n.arguments[0])!; return; }
    if (ts.isElementAccessExpression(n) && literal(n.argumentExpression) !== null) { found = literal(n.argumentExpression)!; return; }
    ts.forEachChild(n, visit);
  };
  visit(e);
  return found;
}

// ---- Angular ------------------------------------------------------------------------------------------------------------

/** Members of the component holding a value read from the address. */
function ngSubjects(cls: ts.ClassDeclaration): Map<string, Subject> {
  const subjects = new Map<string, Subject>();
  const from = (node: ts.Node, rhs: ts.Node): Subject | null => {
    const own = addressRead(rhs);
    if (own) return own.via === "query" && own.param === "" ? { via: "query", param: paramIn(rhs) } : own;
    // In a callback handed to a call on the route's observable: `this.route.fragment.pipe(tap(f => this.tab = f))`.
    for (let up: ts.Node | undefined = node.parent; up && up !== cls; up = up.parent) {
      if (!ts.isCallExpression(up)) continue;
      const read = addressRead(up.expression);
      if (read) return read.via === "query" && read.param === "" ? { via: "query", param: paramIn(rhs) || paramIn(node.parent!) } : read;
    }
    return null;
  };
  const visit = (n: ts.Node) => {
    // this.tab = …
    if (ts.isBinaryExpression(n) && n.operatorToken.kind === ts.SyntaxKind.EqualsToken && ts.isPropertyAccessExpression(n.left)
        && n.left.expression.kind === ts.SyntaxKind.ThisKeyword) {
      const s = from(n, n.right);
      if (s && !subjects.has(n.left.name.text)) subjects.set(n.left.name.text, s);
    }
    // this.tab.set(…), a signal
    if (ts.isCallExpression(n) && ts.isPropertyAccessExpression(n.expression) && n.expression.name.text === "set"
        && ts.isPropertyAccessExpression(n.expression.expression) && n.expression.expression.expression.kind === ts.SyntaxKind.ThisKeyword && n.arguments[0]) {
      const s = from(n, n.arguments[0]);
      const name = n.expression.expression.name.text;
      if (s && !subjects.has(name)) subjects.set(name, s);
    }
    // tab = toSignal(this.route.fragment), tab = this.route.snapshot.fragment
    if (ts.isPropertyDeclaration(n) && n.initializer && ts.isIdentifier(n.name)) {
      const s = addressRead(n.initializer);
      if (s && !subjects.has(n.name.text)) subjects.set(n.name.text, s.via === "query" && s.param === "" ? { via: "query", param: paramIn(n.initializer) } : s);
    }
    ts.forEachChild(n, visit);
  };
  visit(cls);
  return subjects;
}

/** The member a template expression reads: `tab` or `tab()`, on the component itself. */
function ngSubjectName(ast: unknown): string | null {
  let a = ast as Obj | undefined;
  if (a && ctor(a) === "ASTWithSource") a = a.ast as Obj;
  if (!a) return null;
  if (/^(Call|SafeCall)$/.test(ctor(a)) && (a.args as unknown[] | undefined)?.length === 0) a = a.receiver as Obj;
  if (a && /PropertyRead/.test(ctor(a)) && /ImplicitReceiver|ThisReceiver/.test(ctor(a.receiver)) && typeof a.name === "string") return a.name;
  return null;
}

type NgValue = { value: string; code: string; resolved: boolean };

/** A case value: a string literal, or a component member's enum or constant object member. */
function ngValue(ctx: Context, c: AngularComponent, ast: unknown): NgValue | null {
  let a = ast as Obj | undefined;
  if (a && ctor(a) === "ASTWithSource") a = a.ast as Obj;
  if (!a) return null;
  if (ctor(a) === "LiteralPrimitive") return typeof a.value === "string" || typeof a.value === "number" ? { value: String(a.value), code: JSON.stringify(a.value), resolved: true } : null;
  if (!/PropertyRead/.test(ctor(a)) || typeof a.name !== "string") return null;
  const recv = a.receiver as Obj;
  if (/ImplicitReceiver|ThisReceiver/.test(ctor(recv))) {
    const v = memberValue(ctx, c.cls, a.name, null);
    return { value: v ?? a.name, code: a.name, resolved: v !== null };
  }
  if (/PropertyRead/.test(ctor(recv)) && /ImplicitReceiver|ThisReceiver/.test(ctor(recv.receiver)) && typeof recv.name === "string") {
    const v = memberValue(ctx, c.cls, recv.name, a.name);
    return { value: v ?? a.name, code: `${recv.name}.${a.name}`, resolved: v !== null };
  }
  return null;
}

/** A class member's value: `Tabs = Tabs` (an enum or `as const` object) then its `member`; or a member holding a string. */
function memberValue(ctx: Context, cls: ts.ClassDeclaration, name: string, member: string | null): string | null {
  const decl = cls.members.find((m) => ts.isPropertyDeclaration(m) && m.name.getText() === name) as ts.PropertyDeclaration | undefined;
  if (!decl?.initializer) return null;
  if (member === null) return literal(decl.initializer) ?? (ts.isNumericLiteral(decl.initializer) ? decl.initializer.text : null);
  return containerMember(ctx, decl.initializer, member);
}

/** `E.member`'s value where E is an enum, or a constant object literal (`as const` or not). */
function containerMember(ctx: Context, e: ts.Expression, member: string): string | null {
  let s = ctx.checker.getSymbolAtLocation(e);
  if (s && s.flags & ts.SymbolFlags.Alias) { try { s = ctx.checker.getAliasedSymbol(s); } catch { return null; } }
  for (const d of s?.declarations ?? []) {
    if (ts.isEnumDeclaration(d)) {
      const m = d.members.find((x) => x.name.getText() === member);
      if (!m) continue;
      const v = ctx.checker.getConstantValue(m);
      if (v !== undefined) return String(v);
    }
    if (ts.isVariableDeclaration(d) && d.initializer) {
      let init: ts.Expression = d.initializer;
      while (ts.isAsExpression(init) || ts.isSatisfiesExpression(init) || ts.isParenthesizedExpression(init)) init = init.expression;
      if (!ts.isObjectLiteralExpression(init)) continue;
      for (const p of init.properties)
        if (ts.isPropertyAssignment(p) && p.name.getText().replace(/^['"]|['"]$/g, "") === member) {
          const v = literal(p.initializer) ?? (ts.isNumericLiteral(p.initializer) ? p.initializer.text : null);
          if (v !== null) return v;
        }
    }
  }
  return null;
}

/** `x === V` or `V === x` (also `==`), x the subject. */
function ngCompare(ast: unknown, subjects: Map<string, Subject>): { subject: string; value: unknown } | null {
  let a = ast as Obj | undefined;
  if (a && ctor(a) === "ASTWithSource") a = a.ast as Obj;
  if (!a || ctor(a) !== "Binary" || !["===", "=="].includes(a.operation as string)) return null;
  const l = ngSubjectName(a.left), r = ngSubjectName(a.right);
  if (l && subjects.has(l)) return { subject: l, value: a.right };
  if (r && subjects.has(r)) return { subject: r, value: a.left };
  return null;
}

const spanLine = (o: Obj, end = false) => ((o.sourceSpan as { start?: { line?: number }; end?: { line?: number } } | undefined)?.[end ? "end" : "start"]?.line ?? 0);

function angularPages(ctx: Context, c: AngularComponent) {
  const subjects = ngSubjects(c.cls);
  if (subjects.size === 0) return;
  const t = c.template!;
  let parsed;
  try { parsed = parseTemplate(t.text, t.file, { preserveWhitespaces: false }); } catch { return; }
  const templateId = `ts|${t.file}#${c.id.slice(c.id.indexOf("#") + 1)}.template`;
  const scopes = translocoScopes(parsed.nodes);

  const renders = (nodes: unknown): string[] => {
    const ids = new Set<string>();
    const seen = new Set<object>();
    const walk = (n: unknown) => {
      if (!n || typeof n !== "object" || seen.has(n as object)) return;
      seen.add(n as object);
      if (Array.isArray(n)) { n.forEach(walk); return; }
      const o = n as Obj;
      const tag = typeof o.name === "string" && Array.isArray(o.attributes) && Array.isArray(o.children) ? o.name
        : typeof o.tagName === "string" && Array.isArray(o.attributes) ? o.tagName : null;
      if (tag) for (const id of ctx.angular.selectors.get(tag) ?? []) ids.add(id);
      for (const [k, v] of Object.entries(o)) if (!/Span$/.test(k) && v && typeof v === "object") walk(v);
    };
    walk(nodes);
    return [...ids].sort();
  };
  const emit = (subject: string, valueAst: unknown, branch: Obj, children: unknown, scopeOf: Obj) => {
    const v = ngValue(ctx, c, valueAst);
    if (!v) return;
    const s = subjects.get(subject)!;
    const value = s.via === "fragment" ? v.value.replace(/^#/, "") : v.value;
    const prefix = scopes.get(scopeOf) ?? "";
    const keys = [...new Set([prefix ? `${prefix}.${value}` : "", value].filter((k) => k !== ""))];
    ctx.out.fact("ui", "address-page", templateId, t.file, t.line + spanLine(branch), {
      via: s.via, param: s.param, subject, value, code: v.code, resolved: v.resolved ? "1" : "", label: keys.join("|"),
      endLine: String(t.line + spanLine(branch, true)), renders: renders(children).join("\n"),
    });
  };

  const seen = new Set<object>();
  const walk = (node: unknown, ngSwitch: string | null) => {
    if (!node || typeof node !== "object" || seen.has(node as object)) return;
    seen.add(node as object);
    if (Array.isArray(node)) { node.forEach((x) => walk(x, ngSwitch)); return; }
    const o = node as Obj;
    const kind = ctor(o);
    if (kind === "SwitchBlock") {
      const subject = ngSubjectName(o.expression);
      if (subject && subjects.has(subject)) {
        // Before Angular 22 each @case holds its body; from 22, @case lines in a row share one body (a group).
        for (const k of (o.cases as Obj[] | undefined) ?? []) if (k.expression) emit(subject, k.expression, k, k.children, k);
        for (const g of (o.groups as Obj[] | undefined) ?? [])
          for (const k of (g.cases as Obj[] | undefined) ?? []) if (k.expression) emit(subject, k.expression, g, g.children, g);
      }
    }
    if (kind === "IfBlock")
      for (const b of (o.branches as Obj[] | undefined) ?? []) {
        const cmp = b.expression ? ngCompare(b.expression, subjects) : null;
        if (cmp) emit(cmp.subject, cmp.value, b, b.children, b);
      }
    // *ngSwitchCase / *ngIf: a Template whose templateAttrs bind them.
    for (const a of (o.templateAttrs as Obj[] | undefined) ?? []) {
      if (a.name === "ngSwitchCase" && ngSwitch) emit(ngSwitch, a.value, o, o.children, o);
      if (a.name === "ngIf") { const cmp = ngCompare(a.value, subjects); if (cmp) emit(cmp.subject, cmp.value, o, o.children, o); }
    }
    // [ngSwitch]="tab" on an element: its descendants' *ngSwitchCase pick by it.
    let inner = ngSwitch;
    for (const i of (o.inputs as Obj[] | undefined) ?? []) if (i.name === "ngSwitch") { const s = ngSubjectName(i.value); inner = s && subjects.has(s) ? s : null; }
    for (const [k, v] of Object.entries(o)) if (!/Span$/.test(k) && v && typeof v === "object") walk(v, inner);
  };
  walk(parsed.nodes, null);
}

// ---- React --------------------------------------------------------------------------------------------------------------

type ReactEnv = { params: Set<string>; locations: Set<string>; subjects: Map<string, Subject>; searches: Set<string> };

const isCallTo = (e: ts.Node, name: string) => ts.isCallExpression(e) && (ts.isIdentifier(e.expression) ? e.expression.text === name
  : ts.isPropertyAccessExpression(e.expression) && e.expression.name.text === name);

/** What an expression reads from the address in a React component, or null. */
function reactRead(e: ts.Expression, env: ReactEnv): Subject | null {
  while (ts.isParenthesizedExpression(e) || ts.isAsExpression(e) || ts.isNonNullExpression(e)) e = e.expression;
  if (ts.isIdentifier(e)) return env.subjects.get(e.text) ?? null;
  // v ?? 'default', v || 'default'
  if (ts.isBinaryExpression(e) && [ts.SyntaxKind.QuestionQuestionToken, ts.SyntaxKind.BarBarToken].includes(e.operatorToken.kind)) return reactRead(e.left, env);
  if (ts.isCallExpression(e) && ts.isPropertyAccessExpression(e.expression)) {
    const name = e.expression.name.text, recv = e.expression.expression;
    // sp.get('k'), useSearchParams()[0].get('k'), new URLSearchParams(location.search).get('k')
    if (name === "get" && literal(e.arguments[0]) !== null) {
      const isParams = (ts.isIdentifier(recv) && env.params.has(recv.text))
        || (ts.isElementAccessExpression(recv) && isCallTo(recv.expression, "useSearchParams"))
        || isCallTo(recv, "useSearchParams")
        || (ts.isNewExpression(recv) && ts.isIdentifier(recv.expression) && recv.expression.text === "URLSearchParams" && !!recv.arguments?.[0] && isSearch(recv.arguments[0], env));
      if (isParams) return { via: "query", param: literal(e.arguments[0])! };
    }
    // hash.slice(1), hash.substring(1), hash.replace('#', '')
    if (["slice", "substring", "substr", "replace"].includes(name)) return reactRead(recv, env);
  }
  if (ts.isPropertyAccessExpression(e) && e.name.text === "hash" && isLocation(e.expression, env)) return { via: "fragment", param: "" };
  return null;
}

const isLocation = (e: ts.Expression, env: ReactEnv): boolean =>
  (ts.isIdentifier(e) && (env.locations.has(e.text) || e.text === "location"))
  || (ts.isPropertyAccessExpression(e) && e.name.text === "location" && ts.isIdentifier(e.expression) && ["window", "document", "globalThis"].includes(e.expression.text))
  || isCallTo(e, "useLocation");

const isSearch = (e: ts.Expression, env: ReactEnv): boolean =>
  (ts.isIdentifier(e) && env.searches.has(e.text)) || (ts.isPropertyAccessExpression(e) && e.name.text === "search" && isLocation(e.expression, env));

function reactEnv(body: ts.Node): ReactEnv {
  const env: ReactEnv = { params: new Set(), locations: new Set(), subjects: new Map(), searches: new Set() };
  const visit = (n: ts.Node) => {
    if (n !== body && ts.isFunctionLike(n)) return;
    if (ts.isVariableDeclaration(n) && n.initializer) {
      let init = n.initializer;
      while (ts.isParenthesizedExpression(init) || ts.isAsExpression(init) || ts.isNonNullExpression(init)) init = init.expression;
      if (isCallTo(init, "useSearchParams")) {
        if (ts.isIdentifier(n.name)) env.params.add(n.name.text);   // Next.js: the params themselves
        else if (ts.isArrayBindingPattern(n.name) && n.name.elements[0] && ts.isBindingElement(n.name.elements[0]) && ts.isIdentifier(n.name.elements[0].name))
          env.params.add(n.name.elements[0].name.text);
      } else if (isCallTo(init, "useLocation")) {
        if (ts.isIdentifier(n.name)) env.locations.add(n.name.text);
        else if (ts.isObjectBindingPattern(n.name))
          for (const el of n.name.elements) {
            const key = (el.propertyName ?? el.name).getText();
            if (!ts.isIdentifier(el.name)) continue;
            if (key === "hash") env.subjects.set(el.name.text, { via: "fragment", param: "" });
            if (key === "search") env.searches.add(el.name.text);
          }
      } else if (ts.isIdentifier(n.name)) {
        const s = reactRead(init, env);
        if (s) env.subjects.set(n.name.text, s);
      }
    }
    ts.forEachChild(n, visit);
  };
  visit(body);
  return env;
}

function reactValue(ctx: Context, e: ts.Expression): NgValue | null {
  while (ts.isParenthesizedExpression(e) || ts.isAsExpression(e)) e = e.expression;
  const lit = literal(e);
  if (lit !== null) return { value: lit, code: e.getText(), resolved: true };
  if (ts.isNumericLiteral(e)) return { value: e.text, code: e.text, resolved: true };
  if (ts.isPropertyAccessExpression(e)) {
    const v = ts.isEnumMember(ctx.checker.getSymbolAtLocation(e)?.valueDeclaration ?? e) ? ctx.checker.getConstantValue(e) : undefined;
    const resolved = v !== undefined ? String(v) : containerMember(ctx, e.expression, e.name.text);
    return { value: resolved ?? e.name.text, code: e.getText(), resolved: resolved !== null };
  }
  return null;
}

function reactPages(ctx: Context, sf: ts.SourceFile) {
  let components;
  try { components = reactComponents(ctx, sf); } catch { return; }
  for (const c of components) {
    const env = reactEnv(c.body);
    const compare = (cond: ts.Expression): { s: Subject; subject: string; v: NgValue } | null => {
      while (ts.isParenthesizedExpression(cond)) cond = cond.expression;
      if (!ts.isBinaryExpression(cond) || ![ts.SyntaxKind.EqualsEqualsEqualsToken, ts.SyntaxKind.EqualsEqualsToken].includes(cond.operatorToken.kind)) return null;
      for (const [x, y] of [[cond.left, cond.right], [cond.right, cond.left]] as const) {
        const s = reactRead(x, env);
        const v = s ? reactValue(ctx, y) : null;
        if (s && v) return { s, subject: x.getText(), v };
      }
      return null;
    };
    const file = ctx.rel(sf.fileName);
    const emit = (s: Subject, subject: string, v: NgValue, branch: ts.Node) => {
      const value = s.via === "fragment" ? v.value.replace(/^#/, "") : v.value;
      const ids = new Set<string>();
      let markup = false;
      const walk = (n: ts.Node) => {
        if (ts.isJsxOpeningElement(n) || ts.isJsxSelfClosingElement(n)) {
          markup = true;
          const id = ctx.symbolId(ctx.checker.getSymbolAtLocation(n.tagName));
          if (id) ids.add(id);
        }
        ts.forEachChild(n, walk);
      };
      walk(branch);
      // A branch drawing nothing (a handler's `if (tab === 'x') save()`) picks no page.
      if (!markup) return;
      const end = sf.getLineAndCharacterOfPosition(branch.getEnd()).line + 1;
      ctx.out.fact("ui", "address-page", c.id, file, ctx.line(branch), {
        via: s.via, param: s.param, subject, value, code: v.code, resolved: v.resolved ? "1" : "", label: value,
        endLine: String(end), renders: [...ids].sort().join("\n"),
      });
    };
    const visit = (n: ts.Node) => {
      if (n !== c.body && ts.isClassDeclaration(n)) return;
      if (ts.isBinaryExpression(n) && n.operatorToken.kind === ts.SyntaxKind.AmpersandAmpersandToken) {
        const m = compare(n.left);
        if (m) emit(m.s, m.subject, m.v, n.right);
      }
      if (ts.isConditionalExpression(n)) {
        const m = compare(n.condition);
        if (m) emit(m.s, m.subject, m.v, n.whenTrue);
      }
      if (ts.isIfStatement(n)) {
        const m = compare(n.expression);
        if (m) emit(m.s, m.subject, m.v, n.thenStatement);
      }
      if (ts.isSwitchStatement(n)) {
        const s = reactRead(n.expression, env);
        if (s)
          for (const clause of n.caseBlock.clauses) {
            if (!ts.isCaseClause(clause) || clause.statements.length === 0) continue;
            const v = reactValue(ctx, clause.expression);
            if (v) emit(s, n.expression.getText(), v, clause);
          }
      }
      ts.forEachChild(n, visit);
    };
    visit(c.body);
  }
}
