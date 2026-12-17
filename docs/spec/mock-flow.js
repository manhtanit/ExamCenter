'use strict';

const examMock = (() => {
  const appointmentsKey = 'examcenter.mock.appointments.v1';
  const usernameKey = 'examcenter.mock.username';
  const candidateKey = 'examcenter.mock.candidate';
  const sampleDate = '2026-11-20';
  const examTitle = 'Readiness Sample Test B1';
  const roster = [
    ['a', '3:00 PM', 'Sam', 'Rivera', '', true, 'Prepared'],
    ['b', '3:15 PM', 'Casey', 'Chen', '', true, 'Admitted'],
    ['c', '3:30 PM', 'Jamie', 'Rao', '', false, 'Unavailable'],
    ['d', '3:45 PM', 'Alex', 'Jordan', '', true, 'Prepared'],
    ['e', '4:00 PM', 'Taylor', 'Green', 'C7330', true, 'Present'],
    ['f', '4:15 PM', 'Riley', 'Tran', 'C7351', true, 'Prepared'],
  ].map(([id, time, firstName, lastName, ccid, deliverable, state], index) => ({
    id, time, firstName, lastName, ccid, deliverable, state,
    name: lastName + ', ' + firstName, fullName: firstName + ' ' + lastName,
    testingId: 'EC' + (1041 + index), registrationId: String(735104201 + index),
  }));

  function appointments() {
    const states = JSON.parse(sessionStorage.getItem(appointmentsKey) ?? '{}');
    return roster.map(candidate => ({ ...candidate, state: states[candidate.id] ?? candidate.state }));
  }

  function move(id, from, to) {
    if (appointments().find(candidate => candidate.id === id)?.state !== from) return false;
    const states = JSON.parse(sessionStorage.getItem(appointmentsKey) ?? '{}');
    states[id] = to;
    sessionStorage.setItem(appointmentsKey, JSON.stringify(states));
    return true;
  }

  return {
    sampleDate, examTitle, appointments, move,
    username: () => sessionStorage.getItem(usernameKey) ?? '',
    signIn: username => sessionStorage.setItem(usernameKey, username),
    signOut: () => sessionStorage.removeItem(usernameKey),
    selected: () => sessionStorage.getItem(candidateKey),
    select: id => sessionStorage.setItem(candidateKey, id),
    attemptKey: id => 'examcenter.mock.readiness-b1.' + id,
  };
})();
