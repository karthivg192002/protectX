import { spawn, spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, realpathSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { Page, expect, test } from '@playwright/test';
import { PASSWORD, address, expectAccessible, linkFor, shot, totp } from './support';

async function signIn(page: Page, email: string, password = PASSWORD): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
}

async function register(page: Page, email: string): Promise<void> {
  await page.goto('/register');
  await page.getByLabel('Your name').fill('Erin Example');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page.getByText('Check your email')).toBeVisible();
  await page.goto(await linkFor(email, /Verify your email address/));
  await expect(page).not.toHaveURL(/token=/);
  // The link alone is not enough: the password of the registration proves the account is yours (P1-15).
  await page.getByLabel('Password').fill('not my password at all');
  await page.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.getByRole('alert')).toContainText('not the password of the latest registration');
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.getByText('Email address confirmed')).toBeVisible();
}

test('screens before sign-in are accessible and keyboard friendly', async ({ page, browserName }) => {
  const nextKey = 'Tab';
  for (const [path, heading] of [
    ['/login', 'Sign in'],
    ['/register', 'Create an account'],
    ['/forgot-password', 'Forgot your password?'],
    ['/reset-password', 'This link does not work'],
  ] as const) {
    await page.goto(path);
    await expect(page.getByText(heading).first()).toBeVisible();
    await expectAccessible(page, path);
    await shot(page, `before-sign-in${path.replace('/', '-')}`);
  }

  await page.goto('/login');
  await expect(page.getByLabel('Email')).toBeVisible();
  // Safari leaves out links with Tab, unless its user changes that setting, so the order is checked in the others.
  if (browserName === 'webkit') return;
  await page.keyboard.press(nextKey);
  await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused();
  await page.keyboard.press(nextKey);
  await expect(page.getByLabel('Email')).toBeFocused();
  await page.keyboard.press(nextKey);
  await expect(page.getByLabel('Password')).toBeFocused();
  await page.keyboard.press(nextKey);
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Enter your email address.')).toBeVisible();
});

test('register, create an organization, set up two-step sign-in and sign in with it', async ({ page }) => {
  const email = address('erin');
  await register(page, email);

  await signIn(page, email);
  await expect(page.getByText('You are not in an organization yet')).toBeVisible();
  await expect(page.getByText('Set up two-step sign-in. Owners, Admins and Analysts')).toBeVisible();
  await page.getByRole('link', { name: 'Create an organization' }).click();
  await page.getByLabel('Name').fill('Erin Labs');
  await page.getByRole('button', { name: 'Create' }).click();

  // The creator is Owner, and an Owner needs MFA (docs/05-api/02-api-contracts.md).
  await expect(page.getByRole('heading', { name: 'Set up two-step sign-in' })).toBeVisible();
  await expectAccessible(page, 'overview needing MFA');
  await shot(page, 'overview-needs-mfa');
  await page.getByRole('main').getByRole('link', { name: 'Set up' }).click();
  await page.getByRole('button', { name: 'Set up two-step sign-in' }).click();
  await page.getByLabel('Confirm with your password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Continue' }).click();
  const secret = (await page.locator('code').first().textContent())!.trim();
  await expectAccessible(page, 'MFA set-up');
  await shot(page, 'mfa-setup');
  await page.getByLabel('Code from the app').fill(totp(secret));
  await page.getByRole('button', { name: 'Turn on' }).click();
  await expect(page.getByText('Two-step sign-in is on.')).toBeVisible();
  const codes = await page.getByRole('list', { name: 'Recovery codes' }).getByRole('listitem').allTextContents();
  expect(codes).toHaveLength(10);
  await shot(page, 'recovery-codes');
  await page.getByRole('button', { name: 'I saved them' }).click();

  // The session that set up MFA counts as verified, so the Owner can work at once.
  await page.getByRole('link', { name: 'Overview' }).click();
  await expect(page.getByRole('heading', { name: 'Erin Labs' })).toBeVisible();
  await expect(page.getByText('owner')).toBeVisible();
  await expectAccessible(page, 'overview');
  await shot(page, 'overview');

  // A reload keeps the session: the access token is gone, the refresh cookie is not.
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Erin Labs' })).toBeVisible();

  await page.getByRole('button', { name: 'Erin Example' }).click();
  await page.getByText('Sign out').click();
  await expect(page).toHaveURL(/\/login/);
  await page.goto('/account/security');
  await expect(page).toHaveURL(/\/login\?returnUrl=%2Faccount%2Fsecurity/);

  // The code used to turn MFA on cannot be used again, so sign in with a recovery code and return where we were.
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Two-step sign-in' })).toBeVisible();
  await page.getByLabel('Code').fill('000000');
  await page.getByRole('button', { name: 'Verify' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
  await page.getByLabel('Code').fill(codes[0]!);
  await page.getByRole('button', { name: 'Verify' }).click();
  await expect(page.getByRole('heading', { name: 'Account security' })).toBeVisible();
  await expect(page.getByRole('cell', { name: /This device/ })).toBeVisible();
  await expectAccessible(page, 'account security');
  await shot(page, 'account-security');

  // Turning it off needs the password and a code, also a recovery code.
  await page.getByRole('button', { name: 'Turn off' }).click();
  await expect(page.getByLabel('Password')).toBeFocused();
  await expectAccessible(page, 'turn off two-step sign-in');
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByLabel('Code from the app, or a recovery code').fill(codes[1]!);
  await page.getByRole('button', { name: 'Turn off two-step sign-in' }).click();
  await expect(page.getByRole('button', { name: 'Set up two-step sign-in' })).toBeVisible();
});

test('forgotten password: link by email, new password, old one refused', async ({ page }) => {
  const email = address('fay');
  await register(page, email);
  await page.goto('/forgot-password');
  await page.getByLabel('Email').fill(email);
  await page.getByRole('button', { name: 'Send link' }).click();
  await expect(page.getByText('If an account uses this address')).toBeVisible();

  await page.goto(await linkFor(email, /Reset your password/));
  await expect(page).not.toHaveURL(/token=/);
  await page.getByLabel('New password').fill('short');
  await page.getByRole('button', { name: 'Change password' }).click();
  await expect(page.getByText('At least 12 characters').first()).toBeVisible();
  await page.getByLabel('New password').fill('a completely new passphrase');
  await page.getByRole('button', { name: 'Change password' }).click();
  await expect(page.getByText('Password changed')).toBeVisible();

  await signIn(page, email);
  await expect(page.getByRole('alert')).toBeVisible();
  await signIn(page, email, 'a completely new passphrase');
  await expect(page.getByText('You are not in an organization yet')).toBeVisible();
});

test('signed-in users skip the sign-in screens, and links to other sites are ignored', async ({ page }) => {
  const email = address('gus');
  await register(page, email);
  await page.goto('/login?returnUrl=%2F%2Fevil.example');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/localhost:\d+\/$/);
  await page.goto('/login');
  await expect(page).toHaveURL(/localhost:\d+\/$/);
});

/** Opens an ng-zorro select by its label and picks the option with exactly this text. */
async function choose(page: Page, label: string, option: string): Promise<void> {
  await page.getByLabel(label, { exact: true }).click();
  await page.locator(`nz-option-item[title="${option}"]`).filter({ visible: true }).click();
  // Let the list finish closing, so the accessibility check does not measure it half faded.
  await expect(page.locator('.ant-select-dropdown').filter({ visible: true })).toHaveCount(0);
}

/** Turns on MFA for the signed-in user, from the account security page. */
async function setUpMfa(page: Page): Promise<void> {
  await page.goto('/account/security');
  await page.getByRole('button', { name: 'Set up two-step sign-in' }).click();
  await page.getByLabel('Confirm with your password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Continue' }).click();
  const secret = (await page.locator('code').first().textContent())!.trim();
  await page.getByLabel('Code from the app').fill(totp(secret));
  await page.getByRole('button', { name: 'Turn on' }).click();
  await page.getByRole('button', { name: 'I saved them' }).click();
}

test('Phase 1 exit: assets, dashboard, members with roles, and the audit log', async ({ page, browser }) => {
  test.setTimeout(180_000);
  const owner = address('hal');
  await register(page, owner);
  await signIn(page, owner);
  await page.getByRole('link', { name: 'Create an organization' }).click();
  await page.getByLabel('Name').fill('Hal Works');
  await page.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name: 'Set up two-step sign-in' })).toBeVisible();
  await setUpMfa(page);

  // An empty organization has an empty dashboard, not invented figures (AC-019).
  await page.getByRole('link', { name: 'Overview' }).click();
  await expect(page.getByText('No assets yet')).toBeVisible();
  await expectAccessible(page, 'empty dashboard');

  // Register, and be stopped from registering the same domain written differently (AC-014, AC-017).
  await page.getByRole('main').getByRole('link', { name: 'Register an asset' }).first().click();
  await choose(page, 'Type', 'Domain');
  await page.getByLabel('Identifier').fill('Bücher.example');
  await page.getByLabel('Name').fill('Books');
  await page.locator('label').filter({ hasText: '5 · Very high' }).click();
  await expect(page.getByRole('radio', { name: '5 · Very high' })).toBeChecked();
  await choose(page, 'Classification', 'Restricted');
  await page.getByLabel('Tags', { exact: true }).fill('Prod');
  await page.keyboard.press('Enter');
  await page.getByLabel('Tags', { exact: true }).fill('web,shop,');
  await page.getByRole('button', { name: 'Remove tag shop' }).click();
  await expect(page.getByRole('list', { name: 'Tags of this asset' }).getByRole('listitem')).toHaveText([/prod/, /web/]);
  await expectAccessible(page, 'asset form');
  await shot(page, 'asset-form');
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByRole('heading', { name: 'Books' })).toBeVisible();
  await expect(page.getByText('xn--bcher-kva.example', { exact: true })).toBeVisible();
  await expect(page.getByText('Identifier: xn--bcher-kva.example')).toBeVisible();
  await expect(page.getByText('Registered', { exact: true }).first()).toBeVisible();

  await page.goto('/assets/new');
  await choose(page, 'Type', 'Domain');
  await page.getByLabel('Identifier').fill('BÜCHER.example.');
  await page.getByLabel('Name').fill('Again');
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByRole('alert')).toContainText('Already registered as "Books"');

  await page.goto('/assets/new');
  await choose(page, 'Type', 'Server');
  await page.getByLabel('Identifier').fill('web-01');
  await page.getByLabel('Name').fill('Web server');
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByRole('heading', { name: 'Web server' })).toBeVisible();

  // Change, archive and restore; each step is in the history.
  await page.getByRole('link', { name: 'Assets', exact: true }).first().click();
  await page.getByRole('link', { name: 'Books' }).click();
  await page.getByRole('button', { name: 'Edit' }).click();
  await page.getByLabel('Name').fill('Bookshop');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByText('Changes saved.')).toBeVisible();
  await expect(page.getByText('Name: Books → Bookshop')).toBeVisible();
  await page.getByRole('button', { name: 'Archive' }).click();
  await expect(page.getByRole('heading', { name: 'Archive this asset?' })).toBeVisible();
  await page.locator('#confirm-archive').click();
  await expect(page.getByText('Archived. Restore it to change it again.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Restore' }).click();
  await expect(page.getByText('Restored.')).toBeVisible();
  await expect(page.getByText('Status: Archived → Active')).toBeVisible();
  await expectAccessible(page, 'asset detail');
  await shot(page, 'asset-detail');

  // Filters live in the address; the list shows only matching assets.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Assets' }).click();
  const table = page.getByRole('main').getByRole('table');
  await expect(table.getByRole('link')).toHaveText(['Web server', 'Bookshop']);
  await choose(page, 'Type', 'Server');
  await expect(page).toHaveURL(/type=server/);
  await expect(table.getByRole('link')).toHaveText(['Web server']);
  await page.goto('/assets?search=nothing-like-this');
  await expect(page.getByText('No asset matches these filters.')).toBeVisible();
  await page.getByRole('button', { name: 'Clear filters' }).click();
  await expect(table.getByRole('link')).toHaveText(['Web server', 'Bookshop']);
  await expectAccessible(page, 'asset list');
  await shot(page, 'assets');

  // Every figure on the dashboard counts stored data (FR-ASSET-006).
  await page.getByRole('link', { name: 'Overview' }).click();
  await expect(page.getByRole('list', { name: 'Key figures' })).toContainText('Active assets2');
  await expect(page.getByRole('list', { name: 'Key figures' })).toContainText('Very high criticality1');
  await expect(page.getByRole('region', { name: 'Recent changes' })).toContainText('Restored Bookshop');
  await expectAccessible(page, 'dashboard');
  await shot(page, 'dashboard');
  await page.getByRole('region', { name: 'Most used tags' }).getByRole('link', { name: /prod/ }).click();
  await expect(page).toHaveURL(/tag=prod/);
  await expect(page.getByRole('link', { name: 'Bookshop' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Web server' })).toHaveCount(0);

  // Invite a Viewer, who sees and may do less.
  const viewer = address('ivy');
  await page.getByRole('link', { name: 'Members' }).click();
  await page.getByLabel('Email').fill(viewer);
  await page.getByRole('button', { name: 'Send invitation' }).click();
  await expect(page.getByText(`Invitation sent to ${viewer}.`)).toBeVisible();
  await expect(page.getByRole('cell', { name: viewer, exact: true })).toBeVisible();
  await expectAccessible(page, 'members');
  await shot(page, 'members');

  const other = await browser.newContext();
  const ivy = await other.newPage();
  await register(ivy, viewer);
  await ivy.goto(await linkFor(viewer, /You are invited/));
  await ivy.getByLabel('Email').fill(viewer);
  await ivy.getByLabel('Password').fill(PASSWORD);
  await ivy.getByRole('button', { name: 'Sign in' }).click();
  await ivy.getByRole('button', { name: 'Accept invitation' }).click();
  await expect(ivy.getByRole('heading', { name: 'Hal Works' })).toBeVisible();
  const ivyNav = ivy.getByRole('navigation', { name: 'Main' });
  await expect(ivyNav.getByRole('link', { name: 'Assets' })).toBeVisible();
  await expect(ivyNav.getByRole('link', { name: 'Audit log' })).toHaveCount(0);
  await expect(ivy.getByRole('link', { name: 'Register an asset' })).toHaveCount(0);
  await ivyNav.getByRole('link', { name: 'Members' }).click();
  await expect(ivy.getByRole('cell', { name: /Erin Example/ }).first()).toBeVisible();
  await expect(ivy.getByRole('button', { name: /Change roles/ })).toHaveCount(0);
  await expect(ivy.getByRole('heading', { name: 'Invitations' })).toHaveCount(0);

  // The Owner makes the Viewer a Developer; the change applies to the running session at once.
  await page.reload();
  // Both people registered as Erin Example, so find the row by address.
  const row = page.getByRole('row').filter({ hasText: viewer });
  await row.getByRole('button', { name: /Change roles/ }).click();
  await row.locator('nz-select').click();
  await page.locator('nz-option-item[title="Developer"]').filter({ visible: true }).click();
  await page.locator('nz-option-item[title="Viewer"]').filter({ visible: true }).click();
  await page.keyboard.press('Escape');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('Roles of Erin Example changed.')).toBeVisible();
  await ivy.goto('/assets');
  await expect(ivy.getByRole('main').getByRole('link', { name: 'Register an asset' })).toBeVisible();
  await other.close();

  // The audit log has every change, and its hash chain is intact.
  await page.getByRole('link', { name: 'Audit log' }).click();
  await expect(page.getByRole('cell', { name: 'Member roles changed' })).toBeVisible();
  await expect(page.getByRole('cell', { name: 'Invitation accepted' })).toBeVisible();
  await expect(page.getByRole('cell', { name: 'Asset registered' })).toHaveCount(2);
  await page.getByRole('button', { name: /Details of entry/ }).first().click();
  await expect(page.getByText('member.roles_changed')).toBeVisible();
  await page.getByRole('button', { name: 'Check integrity' }).click();
  await expect(page.getByText(/The log is intact: all \d+ entries match their hashes\./)).toBeVisible();
  await page.getByLabel('Action').click();
  await page.getByLabel('Action').fill('asset arch');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('cell', { name: 'Asset archived' })).toHaveCount(1);
  await expect(page.getByRole('cell', { name: 'Asset registered' })).toHaveCount(0);
  await expectAccessible(page, 'audit log');
  await shot(page, 'audit-log');
});

test('sign-in paused after wrong passwords, opened again with the emailed link (CL-20)', async ({ page }) => {
  const email = address('lou');
  await register(page, email);
  for (let i = 0; i < 5; i++) {
    await signIn(page, email, 'a wrong password, typed again');
    await expect(page.getByRole('alert')).toContainText('not correct');
  }
  await signIn(page, email);
  await expect(page.getByRole('alert')).toContainText('not correct');
  await page.goto(await linkFor(email, /Sign-in to your account was paused/));
  await expect(page).not.toHaveURL(/token=/);
  await expect(page.getByRole('heading', { name: 'Open sign-in again' })).toBeVisible();
  await expectAccessible(page, 'unlock');
  await page.getByRole('button', { name: 'Open sign-in' }).click();
  await expect(page.getByText('Sign-in is open again')).toBeVisible();
  await signIn(page, email);
  await expect(page.getByRole('heading', { name: 'Account security' }).or(page.getByRole('link', { name: 'Create an organization' })).first()).toBeVisible();
});

test('platform operator: organizations, users with a reasoned action, and the activity (CL-21)', async ({ page, browser }) => {
  test.setTimeout(120_000);
  const operator = process.env['PROTECTZ_E2E_OPERATOR'];
  test.skip(!operator, 'PROTECTZ_E2E_OPERATOR is set by Browser.Tests');
  const member = address('mo');
  const other = await browser.newContext();
  await register(await other.newPage(), member);
  await other.close();

  await register(page, operator!);
  await signIn(page, operator!);
  const platform = page.getByRole('navigation', { name: 'Main' });
  await expect(platform.getByText('Platform', { exact: true })).toBeVisible({ timeout: 10_000 });
  await platform.getByRole('link', { name: 'Users' }).click();
  await expect(page.getByText('Platform pages need two-step sign-in')).toBeVisible();
  await expectAccessible(page, 'platform without MFA');

  await setUpMfa(page);
  await page.goto('/platform/users');
  await page.getByLabel('Email or name').fill(member);
  await expect(page.getByRole('button', { name: `Disable: ${member}` })).toBeVisible();
  await expect(page.getByRole('button', { name: `Disable: ${operator}` })).toHaveCount(0);
  await expectAccessible(page, 'platform users');
  await page.getByRole('button', { name: `Disable: ${member}` }).click();
  await expect(page.getByRole('region', { name: `Disable: ${member}` })).toBeFocused();
  await page.getByLabel('Reason (recorded in the platform activity)').fill('E2E abuse report');
  const confirmDisable = page.getByRole('region', { name: `Disable: ${member}` }).getByRole('button', { name: 'Disable' });
  await expect(confirmDisable).toBeEnabled();
  // Let the button finish fading in from disabled, so the contrast check does not measure it half way.
  let color = '';
  await expect.poll(async () => { const now = await confirmDisable.evaluate((b) => getComputedStyle(b).backgroundColor); const same = now === color; color = now; return same; }, { intervals: [150] }).toBe(true);
  await expectAccessible(page, 'platform action with reason');
  await confirmDisable.click();
  await expect(page.getByText(`${member}: The account is disabled.`)).toBeVisible();
  await expect(page.getByRole('button', { name: `Enable: ${member}` })).toBeVisible();

  await platform.getByRole('link', { name: 'Activity' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'E2E abuse report' })).toContainText('Account disabled');
  await expectAccessible(page, 'platform activity');
  await platform.getByRole('link', { name: 'Organizations' }).click();
  await expect(page.getByRole('heading', { name: 'Organizations' })).toBeVisible();
  if ((await page.getByRole('button', { name: /^Check audit log/ }).count()) > 0) {
    await page.getByRole('button', { name: /^Check audit log/ }).first().click();
    await expect(page.getByText('entries checked').first()).toBeVisible();
  }
  await expectAccessible(page, 'platform organizations');
  await shot(page, 'platform-organizations');
});

test('file integrity: connect a server, approve a baseline, get an alert for a new script, decide (Phase 3)', async ({ page }) => {
  test.setTimeout(180_000);
  const agent = process.env['PROTECTZ_E2E_AGENT'];
  test.skip(!agent, 'PROTECTZ_E2E_AGENT is set by Browser.Tests');
  const folder = realpathSync(mkdtempSync(join(tmpdir(), 'protectz-e2e-')));
  const site = join(folder, 'site');
  mkdirSync(site);
  writeFileSync(join(site, 'index.html'), '<h1>Hello</h1>');
  const config = join(folder, 'agent.json');

  const owner = address('ida');
  await register(page, owner);
  await signIn(page, owner);
  await page.getByRole('link', { name: 'Create an organization' }).click();
  await page.getByLabel('Name').fill('Ida Hosting');
  await page.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name: 'Set up two-step sign-in' })).toBeVisible();
  await setUpMfa(page);
  const menu = page.getByRole('navigation', { name: 'Main' });
  await menu.getByRole('link', { name: 'Servers' }).click();
  await expect(page.getByText('Register the server as an asset first.')).toBeVisible();
  await expect(page.getByText('No server is connected yet.')).toBeVisible();
  await expectAccessible(page, 'no servers');
  await page.getByRole('main').getByRole('link', { name: 'Register an asset' }).click();
  await choose(page, 'Type', 'Server');
  await page.getByLabel('Identifier').fill('web-01');
  await page.getByLabel('Name').fill('Web server');
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByRole('heading', { name: 'Web server' })).toBeVisible();

  await menu.getByRole('link', { name: 'Servers' }).click();
  await choose(page, 'Server', 'Web server');
  await page.getByRole('button', { name: 'Create a token' }).click();
  const token = (await page.getByText(/^[0-9a-f]{32}\./).textContent())!.trim();
  await expectAccessible(page, 'agent token');
  await shot(page, 'servers-token');
  const enrolled = spawnSync('dotnet', [agent!, 'enrol', '--server', process.env['PROTECTZ_API']!, '--allow', folder, '--data', join(folder, 'data'), '--config', config], { input: `${token}\n`, encoding: 'utf8' });
  expect(enrolled.status, enrolled.stderr).toBe(0);
  const running = spawn('dotnet', [agent!, 'run', '--config', config], { stdio: 'ignore' });
  try {
    await page.reload();
    await expect(page.getByText('Reporting', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Add a directory on Web server' }).click();
    await expect(page.getByLabel(/^Directory/)).toBeFocused();
    await page.getByLabel(/^Directory/).fill(site);
    await page.getByLabel(/^Paths that change/).fill('logs/**');
    await expectAccessible(page, 'add a directory');
    await page.getByRole('button', { name: 'Monitor directory' }).click();
    await expect(page.getByRole('heading', { name: site })).toBeVisible();
    // The agent asks for its settings every minute.
    await expect.poll(async () => { await page.reload(); await expect(page.getByRole('heading', { name: site })).toBeVisible(); return page.getByRole('button', { name: /^Approve current state/ }).count(); }, { timeout: 100_000, intervals: [3000] }).toBe(1);
    await page.getByRole('button', { name: /^Approve current state/ }).click();
    await page.getByLabel(/^Why is the state/).fill('Release 1.0');
    await page.getByRole('button', { name: 'Approve baseline' }).click();
    await expect(page.getByText(/Baseline 1 with 1 file,/)).toBeVisible();
    await expectAccessible(page, 'servers with a baseline');
    await shot(page, 'servers');

    writeFileSync(join(site, 'shell.php'), '<?php system($_GET["c"]);');
    // The number in the header is asked for again every minute; a reload is faster.
    await expect(async () => {
      await page.reload();
      await expect(page.getByRole('link', { name: '1 new alert' })).toBeVisible({ timeout: 3000 });
    }).toPass({ timeout: 40_000 });
    await menu.getByRole('link', { name: 'Overview' }).click();
    await expect(page.getByRole('heading', { name: '1 suspicious change needs a decision' })).toBeVisible();
    await expectAccessible(page, 'overview with a suspicious change');
    await shot(page, 'posture');
    // On a phone nothing is wider than the screen.
    const size = page.viewportSize()!;
    await page.setViewportSize({ width: 390, height: 844 });
    for (const path of ['/', '/servers', '/changes', '/notifications']) {
      await page.goto(path);
      await expect(page.getByRole('main').getByRole('heading', { level: 1 })).toBeVisible();
      await page.waitForLoadState('networkidle');
      expect(await page.evaluate(() => document.documentElement.scrollWidth), `${path} fits a phone`).toBeLessThanOrEqual(390);
      await shot(page, `phone${path.replace('/', '-')}`);
    }
    await page.setViewportSize(size);
    await page.getByRole('link', { name: /new alert/ }).click();
    await expect(page.getByText('Suspicious file changes')).toBeVisible();
    await expect(page.getByText('1 suspicious change that nobody approved.')).toBeVisible();
    await expectAccessible(page, 'alerts');
    await shot(page, 'alerts');
    await page.getByRole('link', { name: 'See the changes' }).click();
    await expect(page.getByRole('row').filter({ hasText: 'shell.php' })).toContainText('New script or program');
    await expectAccessible(page, 'file changes');
    await shot(page, 'changes');
    await page.getByRole('button', { name: 'Confirm malicious: shell.php' }).click();
    await page.getByLabel('Reason (kept with the change)').fill('Web shell');
    await page.getByRole('region', { name: 'Confirm malicious: shell.php' }).getByRole('button', { name: 'Confirm malicious' }).click();
    await expect(page.getByText('shell.php: The change is marked as malicious.')).toBeVisible();
    await expect(page.getByRole('row').filter({ hasText: 'shell.php' })).toContainText('Malicious');
    await expect(page.getByRole('link', { name: /new alert/ })).toHaveCount(0);
  } finally {
    running.kill();
  }
});
