import AxeBuilder from '@axe-core/playwright';
import { Page, expect } from '@playwright/test';
import { createHmac } from 'node:crypto';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

export const PASSWORD = 'correct horse battery staple';

/** A new address for each run, so runs never meet earlier accounts. */
export function address(name: string): string {
  return `${name}-${Date.now().toString(36)}@e2e.example`;
}

/** The link in the newest email to the address, as the API wrote it to the pickup folder. */
export async function linkFor(to: string, subject: RegExp): Promise<string> {
  const folder = process.env['PROTECTZ_MAIL_DIR'];
  if (!folder) throw new Error('PROTECTZ_MAIL_DIR is not set; run through scripts/test-database.sh Browser.Tests.');
  let found: string | undefined;
  const problems = new Map<string, string>();
  const started = Date.now();
  let polls = 0;
  let slowest = 0;
  let lastSeen = '';
  try {
    await expect
      .poll(
        () => {
          const begin = Date.now();
          polls++;
          const mails = readdirSync(folder)
            .map((f) => join(folder, f))
            .sort((a, b) => modified(b) - modified(a))
            .map((f) => decode(readQuietly(f, problems)))
            .filter((m) => m.includes(`To: ${to}`) && subject.test(m.split(/\r?\n\r?\n/)[0] ?? ''));
          found = mails[0]?.match(/https?:\/\/\S+#token=[A-Za-z0-9_-]+/)?.[0];
          lastSeen = `${readdirSync(folder).length} files, ${mails.length} matching, at ${Date.now() - started} ms`;
          slowest = Math.max(slowest, Date.now() - begin);
          return found;
        },
        { message: `email to ${to} matching ${subject}`, timeout: 30_000 },
      )
      .toBeTruthy();
  } catch (error) {
    const files = readdirSync(folder).map((f) => `${f}: ${problems.get(join(folder, f)) ?? 'read'}`);
    const local = to.split('@')[0]!;
    const raw = readdirSync(folder)
      .map((f) => readQuietly(join(folder, f), problems))
      .filter((text) => text.includes(local))
      .map((text) => JSON.stringify(text));
    throw new Error(`${(error as Error).message}\n${polls} polls in ${Date.now() - started} ms, slowest ${slowest} ms; last poll: ${lastSeen}\nFiles, with the last error reading each:\n${files.join('\n')}\nRaw emails naming ${local}:\n${raw.join('\n')}`);
  }
  return found!;
}

function modified(file: string): number {
  try {
    return statSync(file).mtimeMs;
  } catch {
    return 0;
  }
}

/** Empty while the file cannot be read yet, such as while the API writes it; Windows refuses to open it then. */
function readQuietly(file: string, problems: Map<string, string>): string {
  try {
    const text = readFileSync(file, 'utf8');
    problems.delete(file);
    return text;
  } catch (error) {
    problems.set(file, `${(error as NodeJS.ErrnoException).code ?? ''} ${(error as Error).message}`);
    return '';
  }
}

/**
 * Quoted-printable soft line breaks and escapes, only in a message that says it uses them. Decoding any other message
 * broke links whose token began with two hex digits: "#token=18Dh..." became "#token\x18Dh...", so about one email
 * in eight was "not found" although it was there (the browser-test email flake of 28 Dec 2026).
 */
function decode(message: string): string {
  const head = message.split(/\r?\n\r?\n/)[0] ?? '';
  if (!/^Content-Transfer-Encoding:\s*quoted-printable/im.test(head)) return message;
  return message.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/g, (_, hex: string) => String.fromCharCode(parseInt(hex, 16)));
}

/** RFC 6238 code of the base32 secret, for the time step `offset` steps from now. */
export function totp(secret: string, offset = 0): string {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let bits = '';
  for (const c of secret.replace(/=+$/, '').toUpperCase()) bits += alphabet.indexOf(c).toString(2).padStart(5, '0');
  const key = Buffer.from(bits.match(/.{8}/g)!.map((b) => parseInt(b, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30_000) + offset));
  const hmac = createHmac('sha1', key).update(counter).digest();
  const start = hmac[hmac.length - 1]! & 0x0f;
  return ((hmac.readUInt32BE(start) & 0x7fffffff) % 1_000_000).toString().padStart(6, '0');
}

/** WCAG 2.2 AA rules of axe; serious and critical findings fail (AC-084). */
export async function expectAccessible(page: Page, name: string): Promise<void> {
  // Colors are measured, so a button that is still fading in would look too pale.
  await page.evaluate(() =>
    Promise.all(document.getAnimations().filter((a) => a.effect?.getComputedTiming().endTime !== Infinity).map((a) => a.finished.catch(() => undefined))),
  );
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  const serious = results.violations.filter((v) => v.impact === 'serious' || v.impact === 'critical');
  expect(serious.map((v) => `${v.id}: ${v.nodes.map((n) => `${n.target.join(' ')} (${n.any[0]?.message ?? n.failureSummary ?? ''})`).join(', ')}`), `${name} has no serious accessibility violations`).toEqual([]);
}

/** With PROTECTZ_SCREENSHOTS set to a folder, saves the page there for review. */
export async function shot(page: Page, name: string): Promise<void> {
  const folder = process.env['PROTECTZ_SCREENSHOTS'];
  if (folder) await page.screenshot({ path: join(folder, `${name}.png`), fullPage: true });
}
