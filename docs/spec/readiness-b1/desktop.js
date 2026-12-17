'use strict';

const nativeWebView = window.chrome?.webview;
const requests = new Map();
let sequence = 0;

nativeWebView?.addEventListener('message', ({ data }) => {
  const request = requests.get(data.id);
  if (!request) return;
  clearTimeout(request.timeout);
  requests.delete(data.id);
  if (data.error) request.reject(new Error(data.error));
  else request.resolve(data.result);
});

function requestDesktop(action, state) {
  if (!nativeWebView) return Promise.reject(new Error('Open this test in the DM desktop app.'));
  return new Promise((resolve, reject) => {
    const id = ++sequence;
    const timeout = setTimeout(() => {
      requests.delete(id);
      reject(new Error('ExamCenter did not respond. Try again.'));
    }, 25_000);
    requests.set(id, { resolve, reject, timeout });
    nativeWebView.postMessage({ id, action, state });
  });
}

const launchStatus = document.getElementById('launch-status');
const launchError = document.getElementById('launch-error');
const retry = document.getElementById('retry-launch');
const close = document.getElementById('close-launch');
const exam = document.getElementById('exam');
let returnLabel;
const desktopTest = new ReadinessTest(readinessSample, {
  get returnLabel() { return returnLabel; },
  onOpen() {
    launchStatus.hidden = true;
    exam.hidden = false;
  },
  checkpoint: state => requestDesktop('checkpoint', state),
  finish: () => requestDesktop('finish'),
  onComplete() {},
  onReturn: () => requestDesktop('close').catch(error => desktopTest.status(error.message)),
});

async function loadAttempt() {
  retry.hidden = true;
  close.hidden = true;
  launchError.hidden = true;
  try {
    const attempt = await requestDesktop('load');
    returnLabel = attempt.returnLabel;
    desktopTest.openDesktop(attempt);
  } catch (error) {
    launchError.textContent = error.message;
    launchError.hidden = false;
    retry.hidden = false;
    close.hidden = !nativeWebView;
  }
}

retry.addEventListener('click', loadAttempt);
close.addEventListener('click', () => requestDesktop('close').catch(error => { launchError.textContent = error.message; }));
loadAttempt();
