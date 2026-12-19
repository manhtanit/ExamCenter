'use strict';

const readinessStorageKey = 'examcenter.readiness.b1-sample.v1';
const readinessAssetRoot = new URL('.', document.currentScript.src);
function mountReadinessExam() {
  const exam = document.getElementById('exam');
  exam.innerHTML = `
  <header class="readiness-header">
    <div class="readiness-heading"><span class="readiness-brand">DM</span><strong id="exam-name"></strong></div>
    <div class="readiness-status">
      <div class="readiness-progress">
        <div class="readiness-status-line"><label for="progress-meter">Content completed</label><span id="progress"></span></div>
        <progress id="progress-meter" value="0"></progress>
      </div>
      <div class="readiness-attempt" id="attempt-time" hidden><span>Time remaining</span><strong id="attempt-value"></strong></div>
    </div>
    <ol class="readiness-sections" id="sections" aria-label="Test sections"></ol>
  </header>
  <div class="readiness-scroll" id="test-scroll">
    <article class="readiness-card" aria-labelledby="question-title">
      <header class="readiness-prompt">
        <div class="readiness-location" id="section-label"></div>
        <h1 id="question-title" tabindex="-1"></h1>
        <p id="instructions" hidden></p>
      </header>
      <div class="readiness-body" id="question-body"></div>
    </article>
  </div>
  <footer class="readiness-footer">
    <p id="test-status" role="status" hidden></p>
    <div class="readiness-navigation">
      <button type="button" class="test-button" id="previous" hidden>Back</button>
      <button type="button" class="test-button primary" id="next">Next</button>
    </div>
  </footer>
`;
  exam.insertAdjacentHTML('afterend', `<dialog class="readiness-dialog" id="continue-dialog" aria-labelledby="continue-title" aria-describedby="continue-copy">
  <h2 id="continue-title">Response incomplete</h2><p id="continue-copy"></p>
  <div class="button-set">
    <button type="button" class="test-button" id="cancel-advance" autofocus>Cancel</button>
    <button type="button" class="test-button primary" id="confirm-advance">Continue</button>
  </div>
</dialog>`);
}

const readinessTitles = {
  short_answer: 'Read and answer the questions',
  reading_choice: 'Read and choose the answers',
  reading_multiple: 'Read and choose two answers',
  gap_fill: 'Complete the gap',
  read_aloud: 'Read aloud',
  describe_a_picture: 'Describe the picture',
  repeat_sentence: 'Repeat the sentence',
  conversation_short_answer: 'Listen and respond',
  select_different_words: 'Select the different words',
  dictation: 'Write what you hear',
  rewrite: 'Rewrite the passage',
  essay: 'Write an essay',
};

function readinessElement(tag, text = '', className = '') {
  const element = document.createElement(tag);
  element.textContent = text;
  if (className) element.className = className;
  return element;
}

function readinessButton(label, action) {
  const button = readinessElement('button', label, 'test-button');
  button.type = 'button';
  button.addEventListener('click', action);
  return button;
}

const readinessWords = value => value.trim().match(/\S+/g)?.length ?? 0;
const readinessTime = ms => {
  const seconds = Math.max(0, Math.ceil(ms / 1000));
  return Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
};

function saveReadinessRecording(key, blob) {
  return new Promise((resolve, reject) => {
    const open = indexedDB.open('examcenter-readiness-practice', 1);
    open.onupgradeneeded = () => open.result.createObjectStore('responses');
    open.onerror = () => reject(open.error);
    open.onsuccess = () => {
      const database = open.result;
      const transaction = database.transaction('responses', 'readwrite');
      transaction.oncomplete = () => { database.close(); resolve(); };
      transaction.onabort = () => { database.close(); reject(transaction.error); };
      transaction.objectStore('responses').put(blob, key);
    };
  });
}

class ReadinessTest {
  constructor(sample, callbacks) {
    mountReadinessExam();
    this.sample = sample;
    this.callbacks = callbacks;
    this.ui = Object.fromEntries([
      'exam', 'exam-name', 'sections', 'progress', 'progress-meter', 'attempt-time', 'attempt-value', 'section-label', 'question-title', 'instructions',
      'question-body', 'test-scroll', 'test-status', 'previous', 'next', 'continue-dialog', 'continue-copy',
    ].map(id => [id, document.getElementById(id)]));
    this.ui['exam-name'].textContent = sample.title;
    this.setFormVersion(sample.form_version);
    this.ui.previous.addEventListener('click', () => {
      if (this.page.position > 1 && !this.ui.previous.hidden && !this.ui.previous.disabled) this.move(-1);
    });
    this.ui.next.addEventListener('click', () => this.next());
    document.getElementById('confirm-advance').addEventListener('click', () => {
      this.ui['continue-dialog'].close();
      this.move(1);
    });
    document.getElementById('cancel-advance').addEventListener('click', () => this.ui['continue-dialog'].close());
    this.ui['continue-dialog'].addEventListener('close', () => this.ui.next.focus());
    window.addEventListener('pagehide', () => { this.disposePage(); this.stopInput(); });
  }

  setFormVersion(version) {
    clearInterval(this.attemptTicker);
    this.ui['attempt-time'].hidden = true;
    this.formVersion = version;
    this.sections = this.sample.sections.map(section => ({
      ...section, exercises: section.exercises.filter(item =>
        (item.form_version ?? 1) <= version && version <= (item.last_form_version ?? this.sample.form_version)),
    }));
    this.exerciseCount = this.sections.reduce((count, section) => count + section.exercises.length, 0);
    this.ui['progress-meter'].max = this.exerciseCount;
    this.pages = [{ type: 'speaker_check' }, { type: 'mic_check' }];
    this.sections.forEach((section, index) => {
      const [introImage, ...instructionImages] = section.instruction_images ?? [];
      this.pages.push({ type: 'section_intro', section: index, image: introImage });
      if (index === 1) {
        this.pages.push(
          { type: 'listening_intro', section: index, images: instructionImages.slice(0, 2) },
          { type: 'speaking_tips', section: index, images: instructionImages.slice(2) },
        );
      }
      for (const item of section.exercises) this.pages.push({ ...item, section: index });
    });
    this.pages.push({ type: 'end' });
  }

  get page() { return this.pages[this.state.index]; }
  get draft() { return this.state.drafts[this.state.index] ??= {}; }
  freshState() { return { id: crypto.randomUUID(), index: 0, entered: Date.now(), drafts: {}, complete: false, returned: false }; }

  open(firstPageType) {
    this.setFormVersion(this.sample.form_version);
    this.state = this.freshState();
    if (firstPageType) this.state.index = Math.max(0, this.pages.findIndex(page => page.type === firstPageType));
    this.state.formVersion = this.formVersion;
    this.state.expiresAt = Date.now() + this.sample.duration_minutes * 60_000;
    this.callbacks.onOpen(false);
    this.save();
    this.render();
    this.startClock(this.state.expiresAt - Date.now());
  }

  openDesktop({ state, remainingMilliseconds, submitted, formVersion }) {
    this.setFormVersion(formVersion ?? this.sample.form_version);
    this.state = state?.drafts && this.pages[state.index] ? state : this.freshState();
    if (submitted) {
      this.state.index = this.pages.length - 1;
      this.state.complete = true;
    }
    this.callbacks.onOpen(this.state.complete);
    this.render();
    if (!submitted) this.startClock(remainingMilliseconds);
  }

  startClock(remainingMilliseconds) {
    clearInterval(this.attemptTicker);
    this.expired = false;
    this.deadline = performance.now() + Math.max(0, remainingMilliseconds);
    this.attemptTicker = setInterval(() => this.updateDeadline(), 250);
    this.updateDeadline();
  }

  updateDeadline() {
    const ms = this.deadline - performance.now();
    const timer = this.ui['attempt-time'];
    timer.hidden = false;
    const value = readinessTime(ms);
    if (this.ui['attempt-value'].textContent !== value) this.ui['attempt-value'].textContent = value;
    if (ms > 0) return;
    clearInterval(this.attemptTicker);
    clearTimeout(this.delayedCheckpoint);
    this.expired = true;
    if (this.ui['continue-dialog'].open) this.ui['continue-dialog'].close();
    this.stopInput();
    this.state.index = this.pages.length - 1;
    this.render();
    this.status('Time expired. Finish to close this attempt.');
  }

  resume() {
    try {
      const state = JSON.parse(sessionStorage.getItem(this.callbacks.storageKey ?? readinessStorageKey));
      if (!state?.drafts) return;
      this.setFormVersion(state.formVersion ?? 1);
      if (!this.pages[state.index]) return;
      this.state = state;
    } catch {
      return;
    }
    if (this.state.returned) {
      this.callbacks.onComplete();
      this.callbacks.onReturn();
      return true;
    }
    this.callbacks.onOpen(this.state.complete);
    this.render();
    if (!this.state.complete && Number.isFinite(this.state.expiresAt)) this.startClock(this.state.expiresAt - Date.now());
    return true;
  }

  save() {
    if (this.callbacks.checkpoint) {
      if (this.expired || this.state.complete) return;
      clearTimeout(this.delayedCheckpoint);
      this.delayedCheckpoint = setTimeout(async () => {
        try { await this.callbacks.checkpoint(this.state); }
        catch (error) { this.status(error.message); }
      }, 600);
      return;
    }
    try {
      sessionStorage.setItem(this.callbacks.storageKey ?? readinessStorageKey, JSON.stringify(this.state));
      return true;
    } catch {
      this.status('Browser storage is unavailable. This attempt can continue in the current tab.');
      return false;
    }
  }

  status(message = '') {
    const status = this.ui['test-status'];
    status.textContent = message;
    status.hidden = !message;
  }

  header() {
    const completed = this.pages.slice(0, this.state.index).filter(page => page.position);
    this.ui.progress.textContent = completed.length + ' / ' + this.exerciseCount;
    this.ui['progress-meter'].value = completed.length;
    this.ui.sections.replaceChildren(...this.sections.map((part, index) => {
      const step = readinessElement('li');
      const count = completed.filter(page => page.section === index).length;
      const current = this.page.section === index;
      const status = count === part.exercises.length ? 'Completed' : current ? 'In progress' : 'Upcoming';
      if (current) step.setAttribute('aria-current', 'step');
      step.setAttribute('aria-label', part.name + ': ' + count + ' of ' + part.exercises.length + ' exercises completed. ' + status);
      step.append(readinessElement('strong', part.name), readinessElement('small', count + '/' + part.exercises.length));
      return step;
    }));
  }

  render() {
    this.disposePage();
    this.status();
    this.header();
    const page = this.page;
    this.ui.exam.dataset.page = page.type;
    this.ui.exam.dataset.exercise = Boolean(page.position);
    const section = this.sections[page.section];
    this.ui['section-label'].textContent = section
      ? 'Section ' + (page.section + 1) + ' · ' + section.name + (page.position ? ' · ' + page.position + ' of ' + section.exercises.length : '')
      : page.type === 'end' ? '' : 'Equipment check';
    const instruction = this.ui.instructions;
    instruction.hidden = !page.instruction;
    instruction.textContent = page.instruction ?? '';
    this.ui.next.disabled = false;
    const readingQuestion = this.formVersion >= 4 && page.section === 0 && Boolean(page.position);
    this.ui.previous.hidden = !readingQuestion;
    this.ui.previous.disabled = !readingQuestion || page.position === 1;
    const returnLabel = this.callbacks.returnLabel ?? 'Return to Delivery Manager';
    this.ui.next.textContent = page.type === 'end' ? this.state.complete ? returnLabel : 'Finish' : 'Next';
    this.ui['test-scroll'].scrollTop = 0;
    this.ui['question-body'].replaceChildren();
    const titles = {
      speaker_check: 'Check your sound',
      mic_check: 'Check your microphone',
      section_intro: section?.name,
      listening_intro: 'Listening and speaking instructions',
      speaking_tips: 'Speaking tips',
      end: this.state.complete ? 'Practice complete' : 'End of Test',
    };
    this.ui['question-title'].textContent = readinessTitles[page.type] ?? titles[page.type];
    this.ui['question-body'].append(this.content(page, section));
    this.ui['question-title'].focus({ preventScroll: true });
  }

  content(page, section) {
    if (page.type === 'speaker_check') return this.speakerCheck();
    if (page.type === 'mic_check') return this.microphoneCheck();
    if (page.type === 'section_intro') {
      const list = readinessElement('ul');
      list.append(...section.section_instructions.filter((_, index) => page.section !== 1 || index < 6)
        .map(text => readinessElement('li', text)));
      for (const exercise of section.exercises.filter(item => item.form_version === 2 && item.questions))
        list.append(readinessElement('li', exercise.title + ' · ' + exercise.questions.length + ' questions'));
      if (page.section === 0 && this.formVersion === 3)
        list.append(readinessElement('li', 'Choose one answer in four tasks, choose two in three tasks, and type a short answer in three tasks.'));
      if (page.section === 0 && this.formVersion >= 4)
        list.append(readinessElement('li', 'Each of the ten passages has five questions. Use Back to review a previous Reading screen.'));
      return page.image ? this.columns(list, this.image(page.image, '')) : list;
    }
    if (page.type === 'listening_intro') {
      const body = readinessElement('div', '', 'readiness-stack');
      const [play, speaking, recording, natural] = section.section_instructions.slice(6, 10);
      body.append(readinessElement('p', play), this.image(page.images[0], 'Playback control example'),
        readinessElement('p', [speaking, recording, natural].join(' ')),
        this.image(page.images[1], 'Recording control example'));
      return body;
    }
    if (page.type === 'speaking_tips') {
      const list = readinessElement('ul');
      list.append(...section.section_instructions.slice(10).map(text => readinessElement('li', text)));
      const pictures = readinessElement('div', '', 'readiness-stack');
      pictures.append(...page.images.map(asset => this.image(asset, '', 'frame')));
      return this.columns(list, pictures);
    }
    if (page.type === 'end') return readinessElement('p', this.state.complete
      ? 'Your practice attempt is complete.'
      : 'Select Finish to complete your practice attempt.');
    if (page.type === 'short_answer') return this.shortAnswers(page);
    if (page.type === 'reading_choice' || page.type === 'reading_multiple') return this.readingChoices(page);
    if (page.type === 'gap_fill') return this.gapFill(page);
    if (page.type === 'rewrite' || page.type === 'essay') return this.writing(page);
    if (page.type === 'read_aloud') {
      const body = readinessElement('div', '', 'readiness-stack');
      body.append(this.recorder(page), this.passage(page.text));
      return body;
    }
    if (page.type === 'describe_a_picture') {
      return this.columns(this.image(page.images[0], 'Picture for the spoken description', 'frame'), this.recorder(page));
    }
    const body = readinessElement('div', '', 'readiness-stack');
    const spoken = ['repeat_sentence', 'conversation_short_answer'].includes(page.type);
    let armRecording;
    body.append(this.player(page, () => armRecording?.()));
    if (spoken) body.append(this.recorder(page, arm => { armRecording = arm; }));
    if (page.type === 'select_different_words') body.append(this.wordChoices(page.text));
    if (page.type === 'dictation') body.append(this.textField('Type what you hear', 'text', true).label);
    return body;
  }

  columns(left, right) {
    const row = readinessElement('div', '', 'readiness-columns');
    row.append(left, right);
    return row;
  }

  image(asset, alt, treatment = '') {
    const image = readinessElement('img', '', 'readiness-image ' + treatment);
    image.src = new URL(asset.file, readinessAssetRoot).href;
    image.alt = alt;
    if (!alt) image.setAttribute('aria-hidden', 'true');
    image.addEventListener('error', () => this.status('An image could not be loaded. Check the practice files.'));
    return image;
  }

  passage(text, title, background) {
    const box = readinessElement('div', '', 'readiness-passage');
    if (background) box.append(this.image(background, '', 'document'));
    if (title) box.append(readinessElement('h2', title));
    box.append(readinessElement('p', text));
    return box;
  }

  shortAnswers(page) {
    const responses = readinessElement('div', '', 'readiness-stack');
    if (page.pearson_example) {
      const example = readinessElement('div', '', 'readiness-example');
      example.append(readinessElement('strong', 'Example'), readinessElement('p', page.pearson_example.question),
        readinessElement('p', page.pearson_example.response_shown));
      responses.append(example);
    }
    page.questions.forEach((question, index) => {
      const { label, input } = this.textField((index + 1) + '. ' + question, 'answer' + index);
      const hint = readinessElement('small', 'Use no more than three words.');
      hint.id = 'answer-limit-' + index;
      hint.hidden = readinessWords(input.value) <= 3;
      input.setAttribute('aria-describedby', hint.id);
      input.addEventListener('input', () => { hint.hidden = readinessWords(input.value) <= 3; });
      label.append(hint);
      responses.append(label);
    });
    return this.columns(this.passage(page.text, page.title, page.images?.[0]), responses);
  }

  readingChoices(page) {
    const responses = readinessElement('div', '', 'readiness-stack');
    page.questions.forEach((question, index) => {
      const choices = Object.fromEntries(question.choices.map((text, letter) => [String.fromCharCode(65 + letter), text]));
      const caption = page.questions.length === 1 ? question.text : (index + 1) + '. ' + question.text;
      responses.append(this.choiceGroup(caption, choices, 'answer' + index, page.select_count));
    });
    const passage = this.passage(page.text, page.title, page.images?.[1]);
    if (page.images?.[0]) passage.append(this.image(page.images[0], 'Gym entrance', 'frame'));
    return this.columns(passage, responses);
  }

  choiceGroup(caption, choices, field, limit) {
    const group = readinessElement('fieldset', '', 'readiness-choice');
    group.append(readinessElement('legend', caption));
    const selected = new Set(limit ? this.draft[field] ?? [] : []);
    const status = limit ? readinessElement('small', '', 'readiness-choice-status') : null;
    if (status) status.setAttribute('role', 'status');
    const updateSelection = () => {
      status.textContent = selected.size + ' of ' + limit + ' selected';
      for (const input of group.querySelectorAll('input'))
        input.disabled = !input.checked && selected.size >= limit;
    };
    for (const [key, text] of Object.entries(choices)) {
      const label = readinessElement('label');
      const input = readinessElement('input');
      input.type = limit ? 'checkbox' : 'radio';
      input.name = field;
      input.checked = limit ? selected.has(key) : this.draft[field] === key;
      input.addEventListener('change', () => {
        if (limit) {
          if (input.checked) selected.add(key);
          else selected.delete(key);
          this.draft[field] = [...selected];
          updateSelection();
        } else {
          this.draft[field] = key;
        }
        this.save();
      });
      label.append(input, readinessElement('span', key + ' · ' + text));
      group.append(label);
    }
    if (status) {
      group.append(status);
      updateSelection();
    }
    return group;
  }

  gapFill(page) {
    const left = readinessElement('div', '', 'readiness-stack');
    left.append(this.passage(page.text, null, page.images[1]), this.choiceGroup(page.question ?? 'Choose one answer', page.choices, 'choice'));
    return this.columns(left, this.image(page.images[0], '', 'frame'));
  }

  textField(caption, key, multiple = false) {
    const label = readinessElement('label', '', 'readiness-field');
    const input = readinessElement(multiple ? 'textarea' : 'input');
    input.value = this.draft[key] ?? '';
    input.addEventListener('input', () => { this.draft[key] = input.value; this.save(); });
    label.append(readinessElement('span', caption), input);
    return { label, input };
  }

  wordChoices(text) {
    const passage = readinessElement('p', '', 'readiness-words');
    const selected = new Set(this.draft.words ?? []);
    const words = [...text.matchAll(/[\p{L}]+(?:[’'][\p{L}]+)*/gu)];
    let offset = 0;
    words.forEach((match, index) => {
      const [word] = match;
      passage.append(text.slice(offset, match.index));
      const button = readinessButton(word, () => {
        if (!selected.delete(index)) selected.add(index);
        button.setAttribute('aria-pressed', selected.has(index));
        this.draft.words = [...selected];
        this.save();
      });
      button.className = 'readiness-word';
      button.setAttribute('aria-pressed', selected.has(index));
      passage.append(button);
      offset = match.index + word.length;
    });
    passage.append(text.slice(offset));
    return passage;
  }

  writing(page) {
    const body = readinessElement('div', '', 'readiness-stack');
    const { label, input } = this.textField('Your response', 'text', true);
    const excerpt = this.passage(page.text ?? page.question);
    const stats = readinessElement('div', '', 'readiness-counts');
    const count = readinessElement('span', '', 'readiness-counter');
    const timer = readinessElement('span', '', 'readiness-counter readiness-task-time');
    const wordCount = () => { count.textContent = 'Word count: ' + readinessWords(input.value); };
    input.addEventListener('input', wordCount);
    wordCount();
    count.hidden = page.type === 'rewrite';
    stats.append(count, timer);
    body.append(excerpt, label, stats);
    const readUntil = this.state.entered + (page.type === 'rewrite' ? 30_000 : 0);
    const writeUntil = readUntil + (page.type === 'rewrite' ? 90_000 : 600_000);
    const tick = () => {
      const now = Date.now();
      const reading = now < readUntil;
      excerpt.hidden = page.type === 'rewrite' && !reading;
      input.disabled = reading || now >= writeUntil;
      const text = now >= writeUntil ? 'Time expired' : (reading ? 'Reading time: ' : 'Time left: ') + readinessTime((reading ? readUntil : writeUntil) - now);
      if (timer.textContent !== text) timer.textContent = text;
    };
    tick();
    this.pageTicker = setInterval(tick, 200);
    return body;
  }

  player(page, onEnd) {
    const box = readinessElement('div', '', 'readiness-player readiness-playback');
    const audio = readinessElement('audio');
    const label = readinessElement('p', 'Ready', 'readiness-media-state');
    label.setAttribute('role', 'status');
    const progress = readinessElement('progress');
    progress.max = page.audio.duration_seconds;
    progress.value = 0;
    progress.setAttribute('aria-label', 'Playback progress');
    const singlePlay = ['repeat_sentence', 'dictation'].includes(page.type);
    const draft = this.draft;
    const play = readinessButton('Play', async () => {
      play.disabled = true;
      label.textContent = 'Loading audio';
      try { await audio.play(); }
      catch {
        if (!audio.isConnected) return;
        play.disabled = singlePlay && !!draft.played;
        label.textContent = 'Audio could not be played. Try again.';
      }
    });
    audio.autoplay = false;
    audio.preload = 'metadata';
    audio.src = new URL(page.audio.file, readinessAssetRoot).href;
    audio.addEventListener('playing', () => {
      if (!audio.isConnected) return;
      draft.played = true;
      this.save();
      label.textContent = 'Playing';
    });
    audio.addEventListener('timeupdate', () => { progress.value = audio.currentTime; });
    audio.addEventListener('ended', () => {
      if (!audio.isConnected) return;
      label.textContent = 'Complete';
      play.disabled = singlePlay;
      onEnd();
    });
    audio.addEventListener('error', () => {
      if (!audio.isConnected) return;
      label.textContent = 'Audio unavailable. Check the practice files.';
    });
    if (singlePlay && draft.played) {
      label.textContent = 'Playback already used';
      play.disabled = true;
      progress.value = progress.max;
    }
    this.audio = audio;
    const controls = readinessElement('div', '', 'readiness-media-controls');
    controls.append(play, label);
    box.append(readinessElement('h2', 'Playback'), controls, progress, audio);
    return box;
  }

  speakerCheck() {
    const box = readinessElement('div', '', 'readiness-stack readiness-equipment');
    box.append(readinessElement('p', 'Play the test tone and check that you can hear it clearly.'));
    box.append(readinessButton('Play test tone', async () => {
      try { await this.tone(0.45); }
      catch { this.status('The test tone could not be played. Check your sound device.'); }
    }));
    const label = readinessElement('label');
    const checkbox = readinessElement('input');
    checkbox.type = 'checkbox';
    checkbox.checked = this.draft.checked === true;
    this.ui.next.disabled = !checkbox.checked;
    checkbox.addEventListener('change', () => {
      this.draft.checked = checkbox.checked;
      this.ui.next.disabled = !checkbox.checked;
      this.save();
    });
    label.append(checkbox, ' I can hear the test tone');
    box.append(label);
    return box;
  }

  async tone(seconds = 0.16) {
    const context = this.audioContext ??= new AudioContext();
    await context.resume();
    const tone = context.createOscillator();
    const gain = context.createGain();
    tone.frequency.value = 550;
    gain.gain.value = .11;
    tone.connect(gain).connect(context.destination);
    tone.start();
    tone.stop(context.currentTime + seconds);
  }

  microphoneCheck() {
    const box = readinessElement('div', '', 'readiness-stack readiness-equipment');
    box.append(readinessElement('p', 'Record a short sample, play it back and check that your voice is clear.'));
    box.append(this.recorder(this.page));
    return box;
  }

  recorder(page, connectToPlayer) {
    const isCheck = page.type === 'mic_check';
    const box = readinessElement('div', '', 'readiness-player readiness-recording');
    const label = readinessElement('p', isCheck ? 'Ready' : 'Waiting for playback', 'readiness-media-state');
    label.setAttribute('role', 'status');
    const countdown = readinessElement('strong', '', 'readiness-media-clock');
    countdown.hidden = true;
    countdown.setAttribute('aria-label', 'Preparation time remaining');
    const level = readinessElement('meter');
    level.max = 1;
    level.high = .85;
    level.value = 0;
    level.hidden = true;
    level.setAttribute('aria-label', 'Microphone level');
    const draft = this.draft;
    const recorded = readinessElement('audio');
    recorded.controls = true;
    recorded.hidden = true;
    const confirm = readinessButton('Recording sounds clear', () => {
      draft.checked = true;
      this.save();
      label.textContent = 'Equipment check completed';
      confirm.hidden = true;
    });
    confirm.hidden = true;
    recorded.addEventListener('play', () => { confirm.hidden = false; });
    const arm = () => {
      if (!box.isConnected || draft.recording || this.activeRecorder) return;
      if (isCheck) {
        draft.checked = false;
        this.save();
      }
      start();
    };
    const start = async () => {
      record.disabled = true;
      try {
        if (!globalThis.MediaRecorder || !navigator.mediaDevices?.getUserMedia) throw new Error('No microphone support');
        const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        if (!box.isConnected) {
          stream.getTracks().forEach(track => track.stop());
          return;
        }
        this.inputStream = stream;
        const recorder = new MediaRecorder(stream);
        const chunks = [];
        this.activeRecorder = recorder;
        recorder.addEventListener('dataavailable', event => { if (event.data.size) chunks.push(event.data); });
        recorder.addEventListener('stop', async () => {
          this.activeRecorder = null;
          this.stopInput();
          clearTimeout(this.recordTimeout);
          if (!box.isConnected) return;
          stop.hidden = true;
          if (!chunks.length) {
            label.textContent = 'No audio was captured. Try again.';
            record.disabled = false;
            this.ui.next.disabled = false;
            return;
          }
          const blob = new Blob(chunks, { type: recorder.mimeType });
          if (isCheck) {
            if (this.recordingUrl) URL.revokeObjectURL(this.recordingUrl);
            this.recordingUrl = URL.createObjectURL(blob);
            recorded.src = this.recordingUrl;
            recorded.hidden = false;
            confirm.hidden = true;
            label.textContent = 'Complete. Listen to your sample.';
            record.disabled = false;
          } else {
            label.textContent = 'Saving response';
            try {
              this.state.id ??= crypto.randomUUID();
              await saveReadinessRecording(this.state.id + ':' + this.state.index, blob);
              draft.recording = true;
              this.save();
              label.textContent = 'Response recorded';
            } catch {
              label.textContent = 'The recording could not be saved. Try recording again.';
              record.disabled = false;
            }
          }
          this.ui.next.disabled = false;
        });
        recorder.start();
        if (!isCheck) this.tone().catch(() => {});
        this.showMicrophoneLevel(stream, level);
        label.textContent = 'Recording';
        stop.hidden = false;
        this.ui.next.disabled = true;
        if (isCheck || page.type === 'describe_a_picture') {
          this.recordTimeout = setTimeout(() => this.stopRecording(), isCheck ? 8000 : 40_000);
        }
      } catch {
        this.stopInput();
        if (!box.isConnected) return;
        label.textContent = 'Microphone unavailable. Check permissions and try again.';
        record.disabled = false;
      }
    };
    const record = readinessButton(isCheck ? 'Record test sample' : 'Record', arm);
    const stop = readinessButton('Stop recording', () => this.stopRecording());
    stop.hidden = true;
    const heading = readinessElement('div', '', 'readiness-media-heading');
    heading.append(readinessElement('h2', isCheck ? 'Test recording' : 'Record response'), countdown);
    const controls = readinessElement('div', '', 'readiness-media-controls');
    controls.append(record, stop, label);
    box.append(heading, controls, level, recorded, confirm);
    if (draft.recording || draft.checked) {
      label.textContent = isCheck ? 'Equipment check completed' : 'Response recorded';
      record.disabled = !isCheck;
    } else if (!isCheck && !connectToPlayer) {
      const recordAt = this.state.entered + 25_000;
      label.textContent = 'Preparing';
      countdown.hidden = false;
      record.disabled = true;
      const tick = () => {
        const remaining = recordAt - Date.now();
        if (remaining <= 0) {
          clearInterval(this.pageTicker);
          label.textContent = 'Ready to record';
          record.disabled = false;
          countdown.hidden = true;
          return;
        }
        const text = readinessTime(remaining);
        if (countdown.textContent !== text) countdown.textContent = text;
      };
      this.pageTicker = setInterval(tick, 200);
      tick();
    } else if (connectToPlayer) {
      record.disabled = !draft.played;
      if (draft.played) label.textContent = 'Ready to record';
      connectToPlayer(() => {
        label.textContent = 'Ready to record';
        record.disabled = false;
      });
    }
    return box;
  }

  stopRecording() {
    if (this.activeRecorder?.state === 'recording') this.activeRecorder.stop();
  }

  showMicrophoneLevel(stream, meter) {
    let source;
    try {
      const context = this.audioContext ??= new AudioContext();
      source = context.createMediaStreamSource(stream);
      const analyser = context.createAnalyser();
      analyser.fftSize = 1024;
      source.connect(analyser);
      const samples = new Float32Array(analyser.fftSize);
      this.micMonitor = { source, meter };
      context.resume().then(() => {
        if (this.micMonitor?.source !== source) return;
        meter.hidden = false;
        this.micTicker = setInterval(() => {
          analyser.getFloatTimeDomainData(samples);
          const meanSquare = samples.reduce((sum, sample) => sum + sample * sample, 0) / samples.length;
          meter.value = Math.min(1, Math.sqrt(meanSquare) * 4);
        }, 100);
      }).catch(() => {});
    } catch {
      source?.disconnect();
    }
  }

  stopInput() {
    clearInterval(this.micTicker);
    if (this.micMonitor) {
      this.micMonitor.source.disconnect();
      this.micMonitor.meter.hidden = true;
      this.micMonitor = null;
    }
    this.inputStream?.getTracks().forEach(track => track.stop());
    this.inputStream = null;
  }

  disposePage() {
    clearInterval(this.pageTicker);
    clearTimeout(this.recordTimeout);
    this.audio?.pause();
    this.audio = null;
    if (this.recordingUrl) URL.revokeObjectURL(this.recordingUrl);
    this.recordingUrl = null;
  }

  async next() {
    if (this.ui.next.disabled || this.ui['continue-dialog'].open) return;
    if (this.page.type === 'end') {
      if (this.state.complete) {
        this.state.returned = true;
        this.save();
        this.callbacks.onReturn();
      } else {
        this.ui.next.disabled = true;
        clearTimeout(this.delayedCheckpoint);
        try {
          if (!this.expired) await this.callbacks.checkpoint?.(this.state);
          await this.callbacks.finish?.();
          clearInterval(this.attemptTicker);
          this.state.complete = true;
          this.save();
          this.callbacks.onComplete();
          this.render();
        } catch (error) {
          this.ui.next.disabled = false;
          this.status(error.message);
        }
      }
      return;
    }
    const warning = this.incompleteMessage();
    if (warning) {
      this.ui['continue-copy'].textContent = warning;
      this.ui['continue-dialog'].showModal();
    } else this.move(1);
  }

  incompleteMessage() {
    const page = this.page;
    const draft = this.draft;
    switch (page.type) {
      case 'mic_check': return draft.checked ? '' : 'No test recording was made. Continue without checking the microphone?';
      case 'short_answer':
      case 'reading_choice':
        return page.questions.every((_, index) => draft['answer' + index]?.trim()) ? '' : 'Some answers are blank. Continue to the next exercise?';
      case 'reading_multiple':
        return page.questions.every((_, index) => draft['answer' + index]?.length === page.select_count)
          ? '' : 'Choose two answers for each question or continue with your current responses.';
      case 'gap_fill': return draft.choice ? '' : 'No option is selected. Continue to the next exercise?';
      case 'select_different_words': return draft.words?.length ? '' : 'No words are selected. Continue to the next exercise?';
      case 'repeat_sentence':
      case 'conversation_short_answer':
      case 'describe_a_picture':
      case 'read_aloud': return draft.recording ? '' : 'No spoken response was recorded. Continue to the next exercise?';
      case 'essay':
        return readinessWords(draft.text ?? '') >= 75 ? '' : 'Your response has fewer than 75 words. Continue to the end of the test?';
      case 'rewrite':
      case 'dictation': return draft.text?.trim() ? '' : 'Your response is blank. Continue to the next exercise?';
      default: return '';
    }
  }

  async move(direction) {
    if (this.advancing || this.page.type === 'end') return;
    this.advancing = true;
    const nextState = { ...this.state, index: this.state.index + direction, entered: Date.now() };
    if (this.callbacks.checkpoint) {
      clearTimeout(this.delayedCheckpoint);
      const body = this.ui['question-body'];
      const previousWasDisabled = this.ui.previous.disabled;
      body.inert = true;
      this.ui.next.disabled = true;
      this.ui.previous.disabled = true;
      try {
        await this.callbacks.checkpoint(nextState);
        if (this.expired) return;
      } catch (error) {
        if (!this.expired) {
          this.ui.next.disabled = false;
          this.ui.previous.disabled = previousWasDisabled;
          this.status(error.message);
        }
        return;
      } finally {
        body.inert = false;
        this.advancing = false;
      }
    }
    this.state = nextState;
    if (!this.callbacks.checkpoint) this.save();
    this.render();
    this.ui.next.disabled = true;
    const previousWasDisabled = this.ui.previous.disabled;
    this.ui.previous.disabled = true;
    const nextWasDisabled = this.page.type === 'speaker_check' && !this.draft.checked;
    setTimeout(() => {
      this.advancing = false;
      this.ui.next.disabled = nextWasDisabled || this.activeRecorder?.state === 'recording';
      this.ui.previous.disabled = previousWasDisabled;
    }, 300);
  }
}
