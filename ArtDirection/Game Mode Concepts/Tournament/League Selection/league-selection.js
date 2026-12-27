const boards = [
  '../01-local-to-city.png',
  '../02-regional-to-continental.png',
  '../03-intercontinental-to-world.png',
];

const wideArenas = {
  4: { file: 'breakwater-arena.png', position: '70% 65%' },
  8: { file: 'world-premiere-arena.png', position: 'center 5%' },
};

const leagues = [
  { name: 'Backlot Open', lines: ['Backlot', 'Open'], phase: 'WIP-Phase', matches: 5, tier: 'Local match', color: '#fa925a', crop: '58%' },
  { name: 'Signal Invitational', lines: ['Signal', 'Invitational'], phase: 'Pre-Release', matches: 10, tier: 'District exhibition', color: '#a6e2c1', crop: '64%' },
  { name: 'Civic Cup', lines: ['Civic', 'Cup'], phase: 'Official-Phase', matches: 10, tier: 'City championship', color: '#ed827b', crop: '58%' },
  { name: 'Crossline Circuit', lines: ['Crossline', 'Circuit'], phase: 'Season 2', matches: 10, tier: 'Regional circuit', color: '#f3b442', crop: '63%' },
  { name: 'Breakwater Major', lines: ['Breakwater', 'Major'], phase: 'Season 3', matches: 10, tier: 'National major', color: '#82d2c7', crop: '66%' },
  { name: 'Summit Championship', lines: ['Summit', 'Championship'], phase: 'Season 4', matches: 10, tier: 'Continental championship', color: '#b7a0ff', crop: '58%' },
  { name: 'Meridian Masters', lines: ['Meridian', 'Masters'], phase: 'Mid-Game', matches: 10, tier: 'Intercontinental masters', color: '#efbb70', crop: '64%' },
  { name: 'Crown International', lines: ['Crown', 'International'], phase: 'Late-Game', matches: 10, tier: 'Global invitational', color: '#92aafe', crop: '62%' },
  { name: 'World Premiere', lines: ['World', 'Premiere'], phase: 'End-Game', matches: 10, tier: 'World premiere', color: '#f5d5a6', crop: '57%' },
];

const concepts = {
  broadcast: { name: 'Broadcast Desk', initialLeague: 4 },
  passes: { name: 'Fight Passes', initialLeague: 0 },
  main: { name: 'Main Event', initialLeague: 8 },
};

const params = new URLSearchParams(location.search);
let concept = Object.hasOwn(concepts, params.get('concept')) ? params.get('concept') : 'passes';
const requestedLeague = Number(params.get('league'));
let selected = Number.isInteger(requestedLeague) && requestedLeague >= 1 && requestedLeague <= leagues.length
  ? requestedLeague - 1 : concepts[concept].initialLeague;

const tournament = document.querySelector('#tournament');
const conceptOptions = document.querySelector('#concept-options');
const detailsDialog = document.querySelector('#league-details');
const indexLabel = (index) => String(index + 1).padStart(2, '0');
const fighterCount = (league) => league.matches * 4;

if (params.get('capture') === '1') document.body.classList.add('capture');

function art(index, extra = '') {
  const arena = extra === 'hero-art' && wideArenas[index];
  if (arena) {
    return `<span aria-hidden="true" class="league-art ${extra} wide-art" style="--sheet: url('${arena.file}'); --wide-position: ${arena.position}"></span>`;
  }
  const league = leagues[index];
  const sheet = boards[Math.floor(index / 3)];
  return `<span aria-hidden="true" class="league-art ${extra}" style="--sheet: url('${sheet}'); --slice: ${[0, 50, 100][index % 3]}%; --crop: ${league.crop}; --ink: ${league.color}"></span>`;
}

function leagueSelector() {
  return `<nav class="league-selector" aria-label="Tournament leagues">${leagues.map((league, index) => `
    <button type="button" class="league-choice" data-league="${index}" aria-pressed="${index === selected}" style="--ink: ${league.color}">
      ${art(index, 'choice-art')}
      <span class="league-number" aria-hidden="true">${indexLabel(index)}</span>
      <span class="choice-copy"><strong>${league.name}</strong><small>${league.phase}</small></span>
      <span class="choice-marker" aria-hidden="true"></span>
    </button>`).join('')}</nav>`;
}

function eventTitle(league, layout) {
  const title = layout === 'passes' ? league.name : league.lines.map((line) => `<span>${line}</span>`).join(' ');
  return `<div class="event-title">
    <p class="event-kicker"><span>League ${indexLabel(selected)}</span>${selected === 8 ? '' : `<span>${league.tier}</span>`}</p>
    <h2 class="event-name">${title}</h2>
  </div>`;
}

function leagueFacts(league) {
  return `<dl class="league-facts" aria-label="Selected league requirements and reward">
    <div class="fact phase-fact"><dt>Phase</dt><dd>${league.phase}</dd></div>
    <div class="fact match-fact"><dt>Matches</dt><dd>${league.matches}</dd></div>
    <div class="fact fighter-fact"><dt>Fighter requirement</dt><dd><strong>${fighterCount(league)}</strong> <span>unique Fighters</span></dd></div>
    <div class="fact reward-fact"><dt>Diamond reward</dt><dd><i class="diamond" aria-hidden="true"></i><span>Diamonds</span></dd><dd class="reward-status">Payout TBD</dd></div>
  </dl>`;
}

function leagueActions() {
  return `<div class="league-actions">
    <p class="lineup-note"><i class="lineup-icon" aria-hidden="true"></i><span><strong>3 active + 1 reserve</strong><small>One team per Fighter per attempt</small></span></p>
    <button type="button" class="view-league" data-details>League Details <span aria-hidden="true">↗</span></button>
  </div>`;
}

function render(restoreLeagueFocus = false) {
  const league = leagues[selected];
  conceptOptions.innerHTML = Object.entries(concepts).map(([key, option]) =>
    `<button type="button" data-concept="${key}" aria-pressed="${key === concept}">${option.name}</button>`).join('');

  let content;
  if (concept === 'broadcast') {
    content = `<div class="broadcast-layout">
      <div class="broadcast-nav"><h2>Leagues <span>01–09</span></h2>${leagueSelector()}</div>
      <section class="broadcast-feature" aria-label="Selected league">
        <div class="broadcast-art">${art(selected, 'hero-art')}${eventTitle(league, concept)}</div>
        <div class="broadcast-information">${leagueFacts(league)}${leagueActions()}</div>
      </section>
    </div>`;
  } else if (concept === 'passes') {
    content = `<div class="passes-layout">
      ${leagueSelector()}
      <section class="pass-preview" aria-label="Selected league">
        <div class="pass-art">${art(selected, 'hero-art')}</div>
        <div class="pass-information">${eventTitle(league, concept)}${leagueFacts(league)}${leagueActions()}</div>
      </section>
    </div>`;
  } else {
    content = `<div class="main-layout">
      <section class="main-feature" aria-label="Selected league">
        ${art(selected, 'hero-art')}
        ${eventTitle(league, concept)}
        <div class="main-information">${leagueFacts(league)}${leagueActions()}</div>
      </section>
      <div class="main-rail"><h2>Leagues <span>01–09</span></h2>${leagueSelector()}</div>
    </div>`;
  }

  tournament.className = `tournament layout-${concept}`;
  tournament.style.setProperty('--event-ink', league.color);
  tournament.innerHTML = `<header class="game-header">
    <span class="tournament-mark" aria-hidden="true"><i></i><i></i><i></i></span>
    <h1>Tournament</h1><p>League Selection</p>
  </header>${content}`;

  const activeChoice = tournament.querySelector(`[data-league="${selected}"]`);
  const rail = activeChoice.closest('.league-selector');
  if (rail.scrollWidth > rail.clientWidth) {
    const railBounds = rail.getBoundingClientRect();
    const choiceBounds = activeChoice.getBoundingClientRect();
    rail.scrollLeft = choiceBounds.left - railBounds.left - (railBounds.width - choiceBounds.width) / 2;
  }
  if (restoreLeagueFocus) activeChoice.focus({ preventScroll: true });
}

conceptOptions.addEventListener('click', (event) => {
  const button = event.target.closest('[data-concept]');
  if (!button || button.dataset.concept === concept) return;
  concept = button.dataset.concept;
  selected = concepts[concept].initialLeague;
  render();
  conceptOptions.querySelector(`[data-concept="${concept}"]`).focus();
});

tournament.addEventListener('click', (event) => {
  const button = event.target.closest('[data-league]');
  if (button) {
    const index = Number(button.dataset.league);
    if (selected !== index) {
      selected = index;
      render(true);
    }
  }

  if (!event.target.closest('[data-details]')) return;
  const league = leagues[selected];
  detailsDialog.innerHTML = `<form method="dialog">
    <p class="dialog-kicker">League ${indexLabel(selected)} · ${league.phase}</p>
    <h2 id="details-title">${league.name}</h2>
    <p>Draft ${league.matches} teams of three active Fighters and one reserve. Each match has its own Phase and Sub-Phase eligibility rules, which apply to every slot.</p>
    <p>Each Fighter, including their variants, can be assigned to one team per attempt. This league needs ${fighterCount(league)} unique eligible Fighters.</p>
    <p>Reward: Diamonds. Payout TBD.</p>
    <button class="view-league" autofocus>Done</button>
  </form>`;
  detailsDialog.showModal();
});

tournament.addEventListener('keydown', (event) => {
  const button = event.target.closest('[data-league]');
  if (!button) return;

  const direction = {
    ArrowLeft: -1,
    ArrowRight: 1,
    ArrowUp: concept === 'passes' ? -3 : -1,
    ArrowDown: concept === 'passes' ? 3 : 1,
  }[event.key];

  if (!direction) return;
  event.preventDefault();
  selected = Math.max(0, Math.min(leagues.length - 1, Number(button.dataset.league) + direction));
  render(true);
});

render();
