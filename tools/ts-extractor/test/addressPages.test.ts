import { test } from "node:test";
import assert from "node:assert/strict";
import * as fs from "node:fs";
import * as os from "node:os";
import * as path from "node:path";
import { extract } from "../src/extract.ts";

function project(files: Record<string, string>): string {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "stangent-pages-"));
  for (const [name, text] of Object.entries(files)) {
    fs.mkdirSync(path.dirname(path.join(root, name)), { recursive: true });
    fs.writeFileSync(path.join(root, name), text);
  }
  fs.writeFileSync(path.join(root, "package.json"), '{ "name": "t" }');
  fs.writeFileSync(path.join(root, "tsconfig.json"), JSON.stringify({ compilerOptions: { target: "ES2022", module: "ES2022", moduleResolution: "bundler", jsx: "preserve", experimentalDecorators: true }, include: ["src"] }));
  return root;
}

type Fact = { node: string; file: string; line: number; data: Record<string, string> };
function pages(root: string): Fact[] {
  return extract({ tsconfig: path.join(root, "tsconfig.json"), root, projectId: "p", settings: {} }).lines
    .flatMap((l) => (l.t === "fact" && l.kind === "address-page" ? [{ node: l.node as string, file: l.file as string, line: l.line as number, data: l.data as Record<string, string> }] : []));
}
/** `value via param line-endLine [renders short names]`. */
const show = (f: Fact) => `${f.data.value} ${f.data.via}${f.data.param ? ":" + f.data.param : ""} ${f.line}-${f.data.endLine} [${f.data.renders.split("\n").filter(Boolean).map((r) => r.slice(r.lastIndexOf("#") + 1)).join(",")}]${f.data.resolved ? "" : " unresolved"}`;

const ng = (name: string, selector: string, body = "", imports = "") => [
  imports,
  "declare function Component(a: unknown): ClassDecorator;",
  `@Component({ selector: '${selector}', templateUrl: './${name}.html' })`,
  `export class ${name} { ${body} }`,
].join("\n");

const route = "declare class Route { fragment: { pipe(...a: unknown[]): { subscribe(): void } }; queryParamMap: { subscribe(f: (p: { get(k: string): string | null }) => void): void }; snapshot: { fragment: string | null } }\ndeclare function tap<T>(f: (v: T) => void): unknown;\n";

test("Angular: @switch on a member set from the route's fragment; cases by enum, titles under the transloco prefix (D676)", () => {
  const root = project({
    "src/tabs.ts": "export enum Tab { Account = 'account', Users = 'admin-users' }",
    "src/Account.ts": ng("Account", "app-account"), "src/Account.html": "<button>Save</button>",
    "src/Users.ts": ng("Users", "app-users"), "src/Users.html": "<button>Add</button>",
    "src/Settings.ts": ng("Settings", "app-settings", [
      "route!: Route; tab: Tab = Tab.Account; protected readonly Tab = Tab;",
      "constructor() { this.route.fragment.pipe(tap((f: string | null) => { this.tab = (f ?? 'account') as Tab; })); }",
    ].join("\n"), route + "import { Tab } from './tabs';"),
    "src/Settings.html": [
      "<ng-container *transloco=\"let t; prefix: 'settings'\">",
      "  @switch (tab) {",
      "    @case (Tab.Account) {",
      "      @defer { <app-account /> }",
      "    }",
      "    @case (Tab.Users) { <div><app-users /></div> }",
      "  }",
      "</ng-container>",
    ].join("\n"),
  });
  const found = pages(root);
  assert.deepEqual(found.map(show), ["account fragment 3-5 [Account]", "admin-users fragment 6-6 [Users]"]);
  assert.equal(found[0].data.label, "settings.account|account");
  assert.equal(found[0].data.code, "Tab.Account");
  assert.equal(found[0].file, "src/Settings.html");
});

test("Angular: ngSwitch, *ngIf and @if on a query value; a switch on a value not from the address is no page", () => {
  const root = project({
    "src/A.ts": ng("A", "app-a"), "src/A.html": "<p>a</p>",
    "src/B.ts": ng("B", "app-b"), "src/B.html": "<p>b</p>",
    "src/Page.ts": ng("Page", "app-page", [
      "route!: Route; tab = ''; view = 'grid';",
      "ngOnInit() { this.route.queryParamMap.subscribe(p => { this.tab = p.get('tab') ?? ''; }); }",
    ].join("\n"), route),
    "src/Page.html": [
      "<div [ngSwitch]=\"tab\">",
      "  <app-a *ngSwitchCase=\"'alpha'\" />",
      "</div>",
      "<app-b *ngIf=\"tab === 'beta'\" />",
      "@if ('gamma' == tab) { <app-a /> }",
      "@switch (view) { @case ('grid') { <app-b /> } }",
    ].join("\n"),
  });
  assert.deepEqual(pages(root).map(show), ["alpha query:tab 2-2 [A]", "beta query:tab 4-4 [B]", "gamma query:tab 5-5 [A]"]);
});

const reactTypes = [
  "declare function useSearchParams(): [{ get(k: string): string | null }, unknown];",
  "declare function useLocation(): { hash: string; search: string };",
].join("\n");

test("React: useSearchParams with && and a ternary, useLocation's hash in a switch; a toggle from state is no page (D676)", () => {
  const root = project({
    "src/Billing.tsx": "export function Billing() { return <button>Pay</button>; }",
    "src/Profile.tsx": "export function Profile() { return <button>Save</button>; }",
    "src/Settings.tsx": [
      reactTypes,
      "declare function useState<T>(v: T): [T, (v: T) => void];",
      "import { Billing } from './Billing';",
      "import { Profile } from './Profile';",
      "export function Settings() {",
      "  const [params] = useSearchParams();",
      "  const tab = params.get('tab') ?? 'profile';",
      "  const [mode] = useState('list');",
      "  return <div>",
      "    {tab === 'billing' && <Billing />}",
      "    {tab === 'profile' ? <Profile /> : null}",
      "    {mode === 'grid' && <Billing />}",
      "  </div>;",
      "}",
      "export function Help() {",
      "  const { hash } = useLocation();",
      "  switch (hash.slice(1)) {",
      "    case 'faq': return <Profile />;",
      "    default: return null;",
      "  }",
      "}",
    ].join("\n"),
  });
  assert.deepEqual(pages(root).map(show), ["billing query:tab 11-11 [Billing]", "profile query:tab 12-12 [Profile]", "faq fragment 19-19 [Profile]"]);
});
