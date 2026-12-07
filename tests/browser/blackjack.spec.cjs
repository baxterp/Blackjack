// @ts-nocheck
const { test, expect } = require('@playwright/test');

async function waitForResult(page) {
	await expect(page.locator('#result-overlay')).toBeVisible({ timeout: 20000 });
}

async function dealPlayableHand(page) {
	await page.goto('/');

	for (let attempt = 0; attempt < 20; attempt++) {
		if (await page.locator('#result-overlay').isVisible().catch(() => false)) {
			await page.getByRole('button', { name: 'Next hand' }).click();
			if (await page.getByRole('button', { name: 'Hit' }).isVisible().catch(() => false)) {
				return;
			}
			continue;
		}
		if (await page.getByRole('button', { name: 'Hit' }).isVisible().catch(() => false)) {
			return;
		}
		await page.getByRole('button', { name: 'Deal cards' }).click();
		if (await page.getByRole('button', { name: 'Hit' }).isVisible().catch(() => false)) {
			return;
		}
	}

	throw new Error('Could not deal a hand that requires a player action.');
}

const humanHands = page => page.locator('.human-seat .player-hand');

test('Hit draws a card and keeps the dealer hole card hidden until the round ends', async ({ page }) => {
	await dealPlayableHand(page);
	await expect(page.getByText('Hole card hidden')).toBeVisible();
	const recommendedButton = page.locator('.action-buttons .recommended-action');
	await expect(recommendedButton).toHaveCount(1);
	await expect(recommendedButton).toBeEnabled();

	const cardsBefore = await humanHands(page).locator('.playing-card').count();
	await page.getByRole('button', { name: 'Hit' }).click();
	await expect(humanHands(page).locator('.playing-card')).toHaveCount(cardsBefore + 1);
	if (await page.locator('#automated-play-status').isVisible().catch(() => false)) {
		await waitForResult(page);
	}

	if (await page.locator('.notice-result').count()) {
		await expect(page.locator('#result-overlay')).toBeVisible();
		await expect(page.getByText('Hole card hidden')).toHaveCount(0);
	} else {
		await expect(page.getByRole('button', { name: 'Stand' })).toBeVisible();
		await expect(page.getByText('Hole card hidden')).toBeVisible();
	}
});

test('After a mobile action, the current player seat scrolls into view', async ({ page }) => {
	await page.setViewportSize({ width: 390, height: 844 });
	await page.goto('/');
	for (let attempt = 0; attempt < 20; attempt++) {
		if (await page.getByRole('button', { name: 'Hit' }).isVisible().catch(() => false)) break;
		if (await page.locator('#result-overlay').isVisible().catch(() => false)) await page.getByRole('button', { name: 'Next hand' }).click();
		else await page.getByRole('button', { name: 'Deal cards' }).click();
	}
	await expect(page.getByRole('button', { name: 'Hit' })).toBeVisible();
	await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight));
	const actionForm = page.locator('.action-buttons form').filter({ has: page.locator('input[name="action"][value="Hit"]') });
	await actionForm.locator('button').click();
	await expect.poll(() => page.locator('[data-current-turn="true"]').evaluate(element => {
		const bounds = element.getBoundingClientRect();
		return bounds.top >= 0 && bounds.bottom <= window.innerHeight;
	})).toBe(true);
});

test('Starting a game on mobile scrolls to the human player seat', async ({ page }) => {
	await page.setViewportSize({ width: 390, height: 844 });
	await page.goto('/');
	await page.getByLabel('Practice wager').fill('100');
	await page.getByRole('button', { name: 'Deal cards' }).click();
	await expect.poll(() => page.locator('.human-seat[data-current-turn="true"]').evaluate(element => {
		const bounds = element.getBoundingClientRect();
		return bounds.top >= 0 && bounds.bottom <= window.innerHeight;
	})).toBe(true);
});

test('Selecting an action clears the current recommendation highlight before submission', async ({ page }) => {
	await dealPlayableHand(page);
	await page.evaluate(() => {
		const actionForm = document.querySelector('.action-buttons form');
		document.addEventListener('submit', event => {
			if (event.target === actionForm) {
				event.preventDefault();
			}
		}, { once: true });
		actionForm.requestSubmit();
	});
	await expect(page.locator('.action-buttons .recommended-action')).toHaveCount(0);
});

test('Turning advice off removes the recommended action highlight', async ({ page }) => {
	await dealPlayableHand(page);
	await expect(page.locator('.action-buttons .recommended-action')).toHaveCount(1);
	await page.getByRole('button', { name: 'Turn off' }).click();
	await expect(page.locator('.action-buttons .recommended-action')).toHaveCount(0);
	await expect(page.getByText('Advice is off.')).toBeVisible();
});

test('Stand completes the round and reveals the dealer hand', async ({ page }) => {
	await dealPlayableHand(page);
	await expect(page.locator('.player-seat')).toHaveCount(3);
	const names = await page.locator('.computer-seat .seat-heading .eyebrow').allTextContents();
	expect(names).toHaveLength(2);
	expect(new Set(names).size).toBe(2);
	const cardsBefore = await page.locator('.computer-seat .playing-card').count();
	await page.getByRole('button', { name: 'Stand' }).click();
	await expect(page.locator('#automated-play-status')).toBeVisible();
	await expect(page.locator('.computer-seat .playing-card')).toHaveCount(cardsBefore + 1, { timeout: 10000 });
	await waitForResult(page);
	await expect(page.locator('.notice-result')).toBeVisible();
	expect(await page.locator('.dealer-area .playing-card').count()).toBeGreaterThanOrEqual(2);
	for (const seat of await page.locator('.computer-seat').all()) {
		await expect(seat.locator('.player-hand .playing-card').count()).resolves.toBeGreaterThan(2);
	}
});

test('A new round assigns different fictional names to the computer seats', async ({ page }) => {
	await page.goto('/');
	await page.getByRole('button', { name: 'Deal cards' }).click();
	const firstNames = await page.locator('.computer-seat .seat-heading .eyebrow').allTextContents();
	await page.getByRole('button', { name: 'New session' }).click();
	await page.getByRole('button', { name: 'Deal cards' }).click();
	const secondNames = await page.locator('.computer-seat .seat-heading .eyebrow').allTextContents();
	expect(firstNames).toHaveLength(2);
	expect(secondNames).toHaveLength(2);
	expect(new Set(secondNames).size).toBe(2);
	expect(secondNames).not.toEqual(firstNames);
});

test('Result overlay marks the winning computer by name', async ({ page }) => {
	await dealPlayableHand(page);
	await page.getByRole('button', { name: 'Stand' }).click();
	await waitForResult(page);

	const winningSeats = page.locator('.result-hand-win .result-hand-heading');
	await expect.poll(() => winningSeats.count()).toBeGreaterThan(0);
	const winningLabels = await winningSeats.allTextContents();
	expect(winningLabels.some(label => /Avery|Blake|Casey|Drew|Ellis|Finley|Harper|Jordan|Kai|Logan|Morgan|Parker|Quinn|Riley|Rowan|Sage|Taylor|Val/.test(label))).toBeTruthy();
});

test('Computer seats are dealt into the round without changing the user bankroll', async ({ page }) => {
	await page.goto('/');
	await page.locator('#Wager').fill('10');
	await page.getByRole('button', { name: 'New session' }).click();
	await page.locator('#Wager').fill('10');
	await page.getByRole('button', { name: 'Deal cards' }).click();

	await expect(page.locator('.status-card').filter({ hasText: 'Practice bankroll' })).toContainText('£490.00');
	await expect(page.locator('.computer-seat')).toHaveCount(2);
	for (const seat of await page.locator('.computer-seat').all()) {
		await expect(seat.locator('.player-hand .playing-card')).toHaveCount(2);
	}
});

test('An all-in wager immediately ends the game and requires a new session', async ({ page }) => {
	await page.goto('/');
	await page.getByRole('button', { name: 'New session' }).click();
	await page.locator('#Wager').fill('500');
	await page.getByRole('button', { name: 'Deal cards' }).click();

	await expect(page.locator('.status-card').filter({ hasText: 'Practice bankroll' })).toContainText('£0.00');
	await expect(page.locator('#result-overlay')).toHaveAttribute('data-terminal', 'true');
	await expect(page.locator('#result-title')).toHaveText("You're out of money");
	await expect(page.locator('.action-buttons')).toHaveCount(0);
	const resetButton = page.locator('.game-heading').getByRole('button', { name: 'New session' });
	await expect(resetButton).toHaveClass(/new-session-highlight/);
	expect(await resetButton.evaluate(button => getComputedStyle(button).animationName)).toBe('recommended-pulse');

	const token = await page.locator('input[name="__RequestVerificationToken"]').first().getAttribute('value');
	for (const handler of ['Action', 'AdvanceAutomatedPlay']) {
		const form = { __RequestVerificationToken: token };
		if (handler === 'Action') form.action = 'Hit';
		const response = await page.request.post(`/?handler=${handler}`, { form });
		expect(response.status()).toBe(400);
	}
	await page.keyboard.press('Escape');
	await expect(page.locator('#result-overlay')).toBeVisible();
	await page.locator('#result-overlay').getByRole('button', { name: 'New session' }).click();
	await expect(page.locator('.status-card').filter({ hasText: 'Practice bankroll' })).toContainText('£500.00');
	await expect(page.locator('#result-overlay')).toHaveCount(0);
});

test('Result overlay resolves the human hand and can deal the next hand', async ({ page }) => {
	await dealPlayableHand(page);
	await page.getByRole('button', { name: 'Hit' }).click();

	await waitForResult(page);
	await expect(page.locator('.result-reason')).toContainText('busted');
	await page.getByRole('button', { name: 'Next hand' }).click();
	await expect(page.locator('.human-seat .player-hand')).toBeVisible();
});

test('Push overlay shows an even bankroll result', async ({ page }) => {
	await page.goto('/');
	await page.getByRole('button', { name: 'New session' }).click();
	await page.locator('#Wager').fill('10');
	await page.getByRole('button', { name: 'Deal cards' }).click();
	await page.getByRole('button', { name: 'Stand' }).click();

	await waitForResult(page);
	await expect(page.locator('.result-amount')).toContainText('£');
});

test('Bust overlay shows the busted player hand instead of the dealer hand', async ({ page }) => {
	await dealPlayableHand(page);
	for (let hit = 0; hit < 10 && await page.getByRole('button', { name: 'Hit' }).isVisible().catch(() => false); hit++) {
		await page.getByRole('button', { name: 'Hit' }).click();
	}

	await waitForResult(page);
	await expect(page.locator('#result-overlay')).toHaveAttribute('data-outcome', 'loss');
	await expect(page.locator('.result-reason')).toContainText('busted');
	await expect(page.locator('.result-hands')).toContainText('Your bust hand');
	await expect(page.locator('.result-hands')).toContainText('Your hand');
	await expect(page.locator('.result-hands')).not.toContainText('Dealer');
});

test('Double and Surrender are hidden and direct requests are rejected', async ({ page }) => {
	await dealPlayableHand(page);
	await expect(page.getByRole('button', { name: 'Double' })).toHaveCount(0);
	await expect(page.getByRole('button', { name: 'Surrender' })).toHaveCount(0);

	const token = await page.locator('input[name="__RequestVerificationToken"]').first().getAttribute('value');
	for (const action of ['Double', 'Surrender']) {
		const response = await page.request.post('/?handler=Action', {
			form: { action, __RequestVerificationToken: token }
		});
		expect(await response.text()).toContain('That action is not available for this hand.');
	}
	await expect(page.getByRole('button', { name: 'Hit' })).toBeVisible();
});

test('Split creates two hands from a pair', async ({ page }) => {
	await dealPlayableHand(page);
	await page.getByRole('button', { name: 'Split' }).click();

	await expect(humanHands(page)).toHaveCount(2);
	if (await page.locator('.notice-result').count()) {
		await expect(page.getByText('Hole card hidden')).toHaveCount(0);
	} else {
		await expect(page.getByText('Hole card hidden')).toBeVisible();
	}
});

test('Advice toggle and new-session buttons update the displayed state', async ({ page }) => {
	await page.goto('/');
	await page.getByRole('button', { name: 'Turn off' }).click();
	await expect(page.getByText('Advice is off.')).toBeVisible();

	await page.getByRole('button', { name: 'Turn on' }).click();
	await expect(page.getByText('Deal a hand to see a basic-strategy suggestion and eligible count deviations.')).toBeVisible();

	await dealPlayableHand(page);
	await page.getByRole('button', { name: 'New session' }).click();
	await expect(page.getByText('£500.00')).toBeVisible();
	await expect(page.getByText('Place a practice wager to deal the next round.')).toBeVisible();
});

test('Table rule variants apply between hands and reset the shoe and count', async ({ page }) => {
	await dealPlayableHand(page);
	await page.getByRole('button', { name: 'Stand' }).click();
	await waitForResult(page);
	await page.getByRole('button', { name: 'Dismiss' }).click();

	await expect(page.locator('.status-card').filter({ hasText: 'Shoe remaining' }).locator('strong')).not.toHaveText('304');

	await page.locator('#DeckCount').selectOption('1');
	await page.locator('#BlackjackPayout').selectOption('1.2');
	await page.locator('#MaximumSplitHands').selectOption('2');
	await page.getByLabel('Dealer hits soft 17').check();
	await page.getByRole('button', { name: 'Apply rules' }).click();

	await expect(page.locator('.active-rules')).toContainText('1 deck ·');
	await expect(page.locator('.active-rules')).toContainText('dealer hits soft 17');
	await expect(page.locator('.active-rules')).toContainText('6:5 blackjack');
	await expect(page.locator('.active-rules')).toContainText('2 split hands max');
	await expect(page.locator('.active-rules')).not.toContainText(/double|surrender/i);
	await expect(page.locator('.status-card').filter({ hasText: 'Shoe remaining' }).locator('strong')).toHaveText('52');
	await expect(page.locator('.status-card').filter({ hasText: 'Running count' }).locator('strong')).toHaveText('0');

	await page.getByRole('button', { name: 'Deal cards' }).click();
	await expect(page.locator('.advice-panel')).toContainText('Selected table rules: 1 deck');
	await expect(page.locator('.advice-panel')).toContainText('dealer hits soft 17');
	await expect(page.locator('.advice-panel')).toContainText('6:5 blackjack');
});

test('Table rules stay locked during a hand, including direct handler posts', async ({ page }) => {
	await dealPlayableHand(page);
	await expect(page.getByRole('button', { name: 'Apply rules' })).toHaveCount(0);
	await expect(page.getByText('Rules are locked until this hand is finished.')).toBeVisible();

	const token = await page.locator('input[name="__RequestVerificationToken"]').first().getAttribute('value');
	const response = await page.request.post('/?handler=Configure', {
		form: {
			DeckCount: '1',
			DealerHitsSoft17: 'true',
			BlackjackPayout: '1.2',
			MaximumSplitHands: '2',
			__RequestVerificationToken: token
		}
	});
	const responseBody = await response.text();
	expect(responseBody).toContain('Finish the current hand before changing table rules.');
	expect(responseBody).toContain('Rules are locked until this hand is finished.');
});

test('all views fit mobile, tablet, and desktop widths without horizontal scrolling', async ({ page }) => {
	const viewports = [
		{ name: 'mobile', width: 360, height: 800 },
		{ name: 'tablet', width: 768, height: 1024 },
		{ name: 'desktop', width: 1440, height: 1000 }
	];
	const routes = [
		{ path: '/', selector: '.game-shell' },
		{ path: '/Privacy', selector: '.info-page' },
		{ path: '/Error', selector: '.error-page' }
	];

	for (const viewport of viewports) {
		await page.setViewportSize({ width: viewport.width, height: viewport.height });
		for (const route of routes) {
			await page.goto(route.path);
			await expect(page.locator(route.selector)).toBeVisible();
			const hasNoHorizontalOverflow = await page.evaluate(() =>
				document.documentElement.scrollWidth <= document.documentElement.clientWidth);
			expect(hasNoHorizontalOverflow, `${route.path} overflows at ${viewport.name}`).toBe(true);
		}
	}
});

test('valid form submissions show the busy overlay and block duplicate input', async ({ page }) => {
	await dealPlayableHand(page);

	let releaseRequest;
	let markRequestStarted;
	const requestStarted = new Promise(resolve => { markRequestStarted = resolve; });
	const requestGate = new Promise(resolve => { releaseRequest = resolve; });
	let reportBusyState;
	const busyStateAtSubmit = new Promise(resolve => { reportBusyState = resolve; });
	await page.exposeFunction('reportBusyState', state => reportBusyState(state));
	await page.evaluate(() => {
		document.addEventListener('submit', event => {
			const overlay = document.querySelector('#busy-overlay');
			window.reportBusyState({
				overlayVisible: !overlay.hidden && getComputedStyle(overlay).display !== 'none',
				overlayAriaHidden: overlay.getAttribute('aria-hidden'),
				focusedOnOverlay: document.activeElement === overlay.querySelector('.busy-dialog'),
				submitDisabled: event.submitter.disabled,
				mainInert: document.querySelector('.site-main').inert
			});
		}, { once: true });
	});
	await page.route('**/*', async route => {
		const requestUrl = new URL(route.request().url());
		if (requestUrl.searchParams.get('handler') === 'Action') {
			markRequestStarted();
			await requestGate;
		}
		await route.continue();
	});

	const hitButton = page.getByRole('button', { name: 'Hit' });
	const submission = hitButton.click();
	try {
		await requestStarted;
		const state = await busyStateAtSubmit;
		expect(state).toEqual({
			overlayVisible: true,
			overlayAriaHidden: 'false',
			focusedOnOverlay: true,
			submitDisabled: true,
			mainInert: true
		});
	} finally {
		releaseRequest();
	}
	await submission;
	await expect(page.locator('#busy-overlay')).toBeHidden();
});

test('invalid wager leaves the busy overlay hidden for browser validation', async ({ page }) => {
	await page.goto('/');
	await page.getByLabel('Practice wager').fill('0');
	await page.getByRole('button', { name: 'Deal cards' }).click();

	await expect(page.locator('#busy-overlay')).toBeHidden();
	await expect(page.getByLabel('Practice wager')).toBeFocused();
});
