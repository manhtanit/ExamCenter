'use strict';

const examMock = (() => {
  const appointmentsKey = 'examcenter.mock.appointments.v1';
  const bookingsKey = 'examcenter.mock.candidate-bookings.v1';
  const usernameKey = 'examcenter.mock.username';
  const candidateKey = 'examcenter.mock.candidate';
  const sampleDate = '2026-11-20';
  const examTitle = 'Readiness Sample Test B1';
  const durationMinutes = 120;
  const rooms = { R01: 'Room 01', R02: 'Room 02' };
  const dayLabel = date => new Intl.DateTimeFormat('en-US', {
    timeZone: 'UTC', weekday: 'long', month: 'long', day: 'numeric', year: 'numeric',
  }).format(new Date(date + 'T00:00:00Z'));
  const timeLabel = time => new Intl.DateTimeFormat('en-US', {
    timeZone: 'UTC', hour: 'numeric', minute: '2-digit',
  }).format(new Date('2000-01-01T' + time + ':00Z'));
  const roster = [
    ['a', '3:00 PM', 'Sam', 'Rivera', '', true, 'Prepared'],
    ['b', '3:15 PM', 'Casey', 'Chen', '', true, 'Admitted'],
    ['c', '3:30 PM', 'Jamie', 'Rao', '', false, 'Unavailable'],
    ['d', '3:45 PM', 'Alex', 'Jordan', '', true, 'Prepared'],
    ['e', '4:00 PM', 'Taylor', 'Green', 'C7330', true, 'Present'],
    ['f', '4:15 PM', 'Riley', 'Tran', 'C7351', true, 'Prepared'],
  ].map(([id, time, firstName, lastName, ccid, deliverable, state], index) => ({
    id, time, firstName, lastName, ccid, deliverable, state,
    date: sampleDate, hour: Number(time.split(':')[0]) + 12, roomCode: 'R02', roomName: rooms.R02, phone: '+1 (202) 555-0142',
    name: lastName + ', ' + firstName, fullName: firstName + ' ' + lastName,
    testingId: 'EC' + (1041 + index), registrationId: String(735104201 + index),
  }));

  function appointments() {
    const states = JSON.parse(sessionStorage.getItem(appointmentsKey) ?? '{}');
    const bookings = JSON.parse(sessionStorage.getItem(bookingsKey) ?? '[]');
    return [...roster, ...bookings].map(candidate => {
      const saved = states[candidate.id];
      return { ...candidate, state: saved?.state ?? saved ?? candidate.state };
    });
  }

  function addCandidate(id,{firstName,lastName,phone,ccid,regId,date,time,roomCode}) {
    const bookings = JSON.parse(sessionStorage.getItem(bookingsKey) ?? '[]');
    if (bookings.some(booking=>booking.id===id)) return id;
    bookings.push({
      id, firstName, lastName, phone, ccid, date, roomCode, roomName: rooms[roomCode],
      time: timeLabel(time), hour: Number(time.slice(0,2)), registrationId: regId,
      name: lastName + ', ' + firstName, fullName: firstName + ' ' + lastName,
      testingId: 'DM-' + id.replaceAll('-', '').toUpperCase(), state: 'Prepared', deliverable: true,
    });
    sessionStorage.setItem(bookingsKey, JSON.stringify(bookings));
    return id;
  }

  function move(id, from, to, reset = false) {
    if (appointments().find(candidate => candidate.id === id)?.state !== from) return false;
    const states = JSON.parse(sessionStorage.getItem(appointmentsKey) ?? '{}');
    states[id] = { state: to, generation: (states[id]?.generation ?? 0) + Number(reset) };
    sessionStorage.setItem(appointmentsKey, JSON.stringify(states));
    return true;
  }

  function canReset(state) {
    return ['Admitted', 'Present', 'Started', 'Submitted'].includes(state);
  }

  function resetAdmission(id) {
    const state = appointments().find(candidate => candidate.id === id)?.state;
    return canReset(state) && move(id, state, 'Prepared', true);
  }

  function attemptKey(id) {
    const states = JSON.parse(sessionStorage.getItem(appointmentsKey) ?? '{}');
    const generation = states[id]?.generation ?? 0;
    return 'examcenter.mock.readiness-b1.' + id + (generation ? '.' + generation : '');
  }

  return {
    sampleDate, examTitle, durationMinutes, appointments, move, addCandidate, dayLabel, timeLabel, canReset, resetAdmission, attemptKey,
    hasRoom: code => Object.hasOwn(rooms,code),
    username: () => sessionStorage.getItem(usernameKey) ?? '',
    signIn: username => sessionStorage.setItem(usernameKey, username),
    signOut: () => sessionStorage.removeItem(usernameKey),
    selected: () => sessionStorage.getItem(candidateKey),
    select: id => sessionStorage.setItem(candidateKey, id),
  };
})();
