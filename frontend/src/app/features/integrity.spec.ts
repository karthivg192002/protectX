import { describeAlert } from './notifications/notifications.page';
import { decisionsFor } from './integrity/changes.page';
import { IntegrityOverview } from '../core/api/types';
import { postureOf } from './dashboard/posture.component';
import { patterns } from './integrity/servers.page';

describe('Posture', () => {
  const o = (over: Partial<IntegrityOverview> = {}): IntegrityOverview => ({
    generatedAt: '', servers: 2, serversReporting: 2, directories: 3, directoriesWithBaseline: 3, files: 10, openUnexpected: 0, openSuspicious: 0,
    confirmedMalicious: 0, lastComparedAt: null, days: [], ...over,
  });

  it('says what matters most, and never that all is well without monitoring', () => {
    expect(postureOf(o()).tone).toBe('good');
    expect(postureOf(o({ servers: 0, serversReporting: 0, directories: 0, directoriesWithBaseline: 0 })).tone).toBe('none');
    expect(postureOf(o({ directories: 0, directoriesWithBaseline: 0 })).tone).toBe('none');
    expect(postureOf(o({ directoriesWithBaseline: 2 })).title).toBe('1 directory has no approved baseline');
    expect(postureOf(o({ openUnexpected: 1 })).title).toBe('1 change needs a decision');
    expect(postureOf(o({ serversReporting: 1, openUnexpected: 5 })).title).toBe('1 server has stopped reporting');
    expect(postureOf(o({ openSuspicious: 2, openUnexpected: 5, serversReporting: 0 })).title).toBe('2 suspicious changes need a decision');
  });
});

describe('File integrity', () => {
  it('describes alerts from numbers', () => {
    const changes = (unexpected: number, suspicious: number) => describeAlert({ kind: 'integrity.changes', data: { unexpected, suspicious, directoryId: 'd-1' } });
    expect(changes(1, 0)).toEqual({ title: 'Unexpected file changes', text: '1 unexpected change that nobody approved.', link: '/changes', query: { directoryId: 'd-1' } });
    expect(changes(3, 2).title).toBe('Suspicious file changes');
    expect(changes(3, 2).text).toBe('2 suspicious changes and 3 unexpected changes that nobody approved.');
    expect(describeAlert({ kind: 'agent.signalled', data: { signal: 'request_repeated' } }).text).toContain('Another computer');
    expect(describeAlert({ kind: 'something.new', data: {} }).title).toBe('something.new');
  });

  it('offers only decisions that change something', () => {
    expect(decisionsFor({ classification: 'approved' })).toEqual([]);
    expect(decisionsFor({ classification: 'unexpected' })).toEqual(['approve', 'confirm-malicious']);
    expect(decisionsFor({ classification: 'confirmed_malicious' })).toEqual(['approve']);
  });

  it('reads patterns line by line', () => {
    expect(patterns(' logs/** \n\n*.tmp\n')).toEqual(['logs/**', '*.tmp']);
    expect(patterns('  ')).toEqual([]);
  });
});
