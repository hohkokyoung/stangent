import { test } from "node:test";
import assert from "node:assert/strict";
import * as fs from "node:fs";
import * as os from "node:os";
import * as path from "node:path";
import { extract } from "../src/extract.ts";

function project(files: Record<string, string>): string {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "stangent-groups-"));
  for (const [name, text] of Object.entries(files)) {
    fs.mkdirSync(path.dirname(path.join(root, name)), { recursive: true });
    fs.writeFileSync(path.join(root, name), text);
  }
  fs.writeFileSync(path.join(root, "package.json"), '{ "name": "t" }');
  fs.writeFileSync(path.join(root, "tsconfig.json"), JSON.stringify({ compilerOptions: { target: "ES2022", module: "ES2022", moduleResolution: "bundler", jsx: "preserve", experimentalDecorators: true }, include: ["src"] }));
  return root;
}

type Fact = { file: string; line: number; data: Record<string, string> };
function groups(root: string): Fact[] {
  return extract({ tsconfig: path.join(root, "tsconfig.json"), root, projectId: "p", settings: {} }).lines
    .flatMap((l) => (l.t === "fact" && l.kind === "page-group" ? [{ file: l.file as string, line: l.line as number, data: l.data as Record<string, string> }] : []));
}
/** `index name [refs] label`. */
const show = (f: Fact) => `${f.data.index} ${f.data.name} [${f.data.refs.split("\n").join(", ")}] ${f.data.label}`;

test("Angular: headings named by an enum under the template's transloco prefix; entries made by `new` with an enum member (D679)", () => {
  const root = project({
    "src/nav.ts": [
      "declare function Component(a: unknown): ClassDecorator;",
      "export enum Tab { Account = 'account', Users = 'admin-users', Media = 'admin-media' }",
      "export enum Section { Account = 'account-section-title', Server = 'server-section-title' }",
      "class Item { constructor(public fragment: Tab, public roles: string[] = []) {} }",
      "@Component({ selector: 'app-nav', templateUrl: './nav.html' })",
      "export class Nav {",
      "  sections: { title: Section; children: Item[] }[] = [];",
      "  constructor() {",
      "    this.sections = [",
      "      { title: Section.Account, children: [new Item(Tab.Account)] },",
      "      { title: Section.Server, children: [new Item(Tab.Users, ['Admin']), new Item(Tab.Media)] },",
      "    ];",
      "  }",
      "}",
    ].join("\n"),
    "src/nav.html": "<ng-container *transloco=\"let t; prefix:'settings'\">@for (s of sections; track s.title) { <h5>{{t(s.title)}}</h5> }</ng-container>",
  });
  const found = groups(root);
  assert.deepEqual(found.map(show), [
    "1 account-section-title [account|Tab.Account] settings.account-section-title|account-section-title",
    "2 server-section-title [admin-users|Tab.Users, admin-media|Tab.Media] settings.server-section-title|server-section-title",
  ]);
  assert.equal(found[0].data.code, "Section.Account");
  assert.equal(found[0].data.literal, "");
  assert.equal(found[0].data.list, "src/nav.ts:9");
});

test("React: headings written as words, entries as addresses with `#` or a query value (D679)", () => {
  const root = project({
    "src/menu.ts": [
      "export const menu = [",
      "  { label: 'Account', items: [{ label: 'Profile', to: '/settings#profile' }, { label: 'Keys', to: '/settings?tab=keys' }] },",
      "  { label: 'Server', items: [{ label: 'Media', to: '/settings#media' }] },",
      "];",
    ].join("\n"),
  });
  assert.deepEqual(groups(root).map(show), [
    "1 Account [Profile|, profile|, Keys|, keys|] Account",
    "2 Server [Media|, media|] Server",
  ]);
  assert.equal(groups(root)[0].data.literal, "1");
});

test("One heading alone, or objects with no list, are no group (D679)", () => {
  const root = project({
    "src/a.ts": [
      "export const one = [{ title: 'Account', children: ['account'] }];",
      "export const flat = [{ title: 'A', to: '#a' }, { title: 'B', to: '#b' }];",
    ].join("\n"),
  });
  assert.deepEqual(groups(root), []);
});
