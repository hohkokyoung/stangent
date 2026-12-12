import ts from "typescript";
import { parseTemplate } from "@angular/compiler";
import type { Context } from "./extract.ts";
import { NAME_PROPS, isKeyName, label, propName, translocoScopes } from "./menu.ts";
import { stringValue } from "./values.ts";

/**
 * D679: the headings an app's own menu sorts its pages under (Kavita's settings menu: "Account", "Server", "Kavita+"), as
 * `page-group` facts. Read from data: a list of two or more headings, each an object with a name-like property (`title`,
 * `label`, … or a key-named one, `titleKey`) and a list under any other property (`children`, `items`) naming a value. Each entry of that
 * list names values: a constant read to its string (`SettingsTabId.Account` → `account`), a string (`'account'`, or the part
 * after `#` or a query value of an address: `/settings#account`, `?tab=account`), the first argument of a call or `new`
 * (`new SideNavItem(SettingsTabId.Account)`), or such values held by an object's properties. Nothing here knows which values
 * are pages: the inventory joins these to the `address-page` facts by code and value, and keeps a list only when it names
 * pages of one switch under two or more headings.
 *
 * Data: `list` (the list's `file:line`), `index` (the heading's place, from 1), `name` (the name as written or read to its
 * string), `code` (the name's expression as written), `literal` (`1` when written as a string there), `label` (title keys,
 * `|`-joined: a translate call's key; else the name under each transloco prefix of the component's template, then the
 * name), and `refs` (one `value|code` per line; `code` empty for a string).
 */
export function pageGroupFacts(ctx: Context, sf: ts.SourceFile) {
  if (sf.isDeclarationFile) return;
  const prefixes = new Map<ts.ClassDeclaration, string[]>();
  const visit = (n: ts.Node) => {
    if (ts.isArrayLiteralExpression(n)) {
      const headings = n.elements.map((e) => heading(ctx, e)).filter((h): h is Heading => h !== null && h.refs.length > 0);
      if (headings.length >= 2) {
        emit(ctx, n, headings, templatePrefixes(ctx, n, prefixes));
        return;
      }
    }
    ts.forEachChild(n, visit);
  };
  visit(sf);
}

type Heading = { node: ts.ObjectLiteralExpression; name: string; key: string; code: string; literal: boolean; refs: string[] };

const strip = (e: ts.Expression): ts.Expression => {
  while (ts.isParenthesizedExpression(e) || ts.isAsExpression(e) || ts.isSatisfiesExpression(e) || ts.isNonNullExpression(e)) e = e.expression;
  return e;
};
const lower = (s: string) => s.toLowerCase();

/** An object with a name and a list under another property; null for anything else. */
function heading(ctx: Context, el: ts.Expression): Heading | null {
  const o = strip(el);
  if (!ts.isObjectLiteralExpression(o)) return null;
  let name: { name: string; key: string } | null = null, code = "", literal = false;
  let list: ts.ArrayLiteralExpression | null = null;
  for (const nameProp of NAME_PROPS)
    for (const p of o.properties) {
      const n = propName(p);
      if (name || n === null || lower(n) !== lower(nameProp) || !ts.isPropertyAssignment(p)) continue;
      name = label(ctx, p.initializer);
      code = p.initializer.getText().replace(/\s+/g, " ");
      literal = ts.isStringLiteral(strip(p.initializer)) || ts.isNoSubstitutionTemplateLiteral(strip(p.initializer));
    }
  for (const p of o.properties) {
    const n = propName(p);
    if (n === null || !ts.isPropertyAssignment(p)) continue;
    if (!name && isKeyName(n)) {
      const v = stringValue(p.initializer, ctx.checker);
      if (v) { name = { name: "", key: v }; code = p.initializer.getText(); }
      continue;
    }
    if (NAME_PROPS.some((x) => lower(x) === lower(n))) continue;
    const arr = strip(p.initializer);
    if (!list && ts.isArrayLiteralExpression(arr)) list = arr;
  }
  if (!name || !list) return null;
  const refs = [...new Set(list.elements.flatMap((e) => refsOf(ctx, e, 0)))];
  return { node: o, name: name.name, key: name.key, code, literal, refs };
}

/** The values an entry names, `value|code`. */
function refsOf(ctx: Context, el: ts.Expression, depth: number): string[] {
  const e = strip(el);
  if (depth > 2) return [];
  if (ts.isNewExpression(e) || ts.isCallExpression(e)) return e.arguments?.[0] ? refsOf(ctx, e.arguments[0], depth + 1) : [];
  if (ts.isObjectLiteralExpression(e))
    return e.properties.flatMap((p) => (ts.isPropertyAssignment(p) && !ts.isArrayLiteralExpression(strip(p.initializer))
      && !ts.isObjectLiteralExpression(strip(p.initializer)) ? refsOf(ctx, p.initializer, depth + 1) : []));
  if (ts.isStringLiteral(e) || ts.isNoSubstitutionTemplateLiteral(e)) return addressValues(e.text).map((v) => `${v}|`);
  if (ts.isPropertyAccessExpression(e) || ts.isIdentifier(e)) {
    const v = constantOf(ctx, e);
    return v === null ? [] : addressValues(v).map((x) => `${x}|${e.getText()}`);
  }
  return [];
}

/** A constant's string: an enum member (`getConstantValue`), or what the name was set to. */
function constantOf(ctx: Context, e: ts.PropertyAccessExpression | ts.Identifier): string | null {
  let s = ctx.checker.getSymbolAtLocation(e);
  if (s && s.flags & ts.SymbolFlags.Alias) { try { s = ctx.checker.getAliasedSymbol(s); } catch { return null; } }
  const d = s?.valueDeclaration;
  if (d && ts.isEnumMember(d)) {
    const v = ctx.checker.getConstantValue(d);
    return v === undefined ? null : String(v);
  }
  if (!d || !(ts.isPropertyAssignment(d) || ts.isVariableDeclaration(d))) return null;
  return stringValue(e, ctx.checker);
}

/** A value as it is, or the part of an address that picks a page: after `#`, and each query value. */
function addressValues(v: string): string[] {
  if (v.trim() === "") return [];
  const out = new Set<string>();
  const hash = v.indexOf("#");
  if (hash >= 0 && v.slice(hash + 1)) out.add(v.slice(hash + 1));
  for (const m of v.matchAll(/[?&][^=&#]+=([^&#]+)/g)) out.add(m[1]);
  if (out.size === 0) out.add(v);
  return [...out];
}

/** The transloco prefixes of the Angular component's template holding this list, so `settings.<name>` is tried as a key. */
function templatePrefixes(ctx: Context, n: ts.Node, cache: Map<ts.ClassDeclaration, string[]>): string[] {
  for (const c of ctx.angular.components.values()) {
    if (c.cls.getSourceFile() !== n.getSourceFile() || n.pos < c.cls.pos || n.end > c.cls.end) continue;
    if (!cache.has(c.cls)) {
      let found: string[] = [];
      if (c.template) {
        try { found = [...new Set(translocoScopes(parseTemplate(c.template.text, c.template.file, { preserveWhitespaces: false }).nodes).values())].sort(); }
        catch { found = []; }
      }
      cache.set(c.cls, found);
    }
    return cache.get(c.cls)!;
  }
  return [];
}

function emit(ctx: Context, list: ts.ArrayLiteralExpression, headings: Heading[], prefixes: string[]) {
  const at = `${ctx.rel(list.getSourceFile().fileName)}:${ctx.line(list)}`;
  headings.forEach((h, i) => {
    const keys = h.key ? [h.key] : [...prefixes.map((p) => `${p}.${h.name}`), h.name];
    ctx.out.fact("ui", "page-group", ctx.ownerId(h.node), ctx.rel(h.node.getSourceFile().fileName), ctx.line(h.node), {
      list: at, index: String(i + 1), name: h.name || h.key, code: h.code, literal: h.literal ? "1" : "",
      label: [...new Set(keys.filter((k) => k !== ""))].join("|"), refs: h.refs.join("\n"),
    });
  });
}
