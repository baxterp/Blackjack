(() => {
		const overlay = document.getElementById('busy-overlay');
		let submissionPending = false;
		const resultOverlay = document.getElementById('result-overlay');
		const resultDialog = resultOverlay?.querySelector('.result-dialog');
		const tablePanel = document.querySelector('.table-panel');
		const automatedForm = document.getElementById('automated-play-form');
		const scrollToActionsKey = 'blackjack-scroll-to-actions';
		if (window.matchMedia('(max-width: 620px)').matches) {
			requestAnimationFrame(() => {
				const currentTurn = document.querySelector('[data-current-turn="true"]');
				const actionPanel = document.querySelector('.action-panel');
				const target = currentTurn ?? (sessionStorage.getItem(scrollToActionsKey) === 'true' ? actionPanel : null);
				if (!target) return;
				target.scrollIntoView({ behavior: 'smooth', block: 'center' });
				sessionStorage.removeItem(scrollToActionsKey);
			});
		} else {
			sessionStorage.removeItem(scrollToActionsKey);
		}

		const cardMarkup = card => `<div class="playing-card${card.isRed ? ' card-red' : ''}"><span class="card-corner"><span class="card-rank">${card.rank}</span><span class="card-suit">${card.suit}</span></span><span class="card-center">${card.suit}</span></div>`;
		const updateAutomatedTable = state => {
				const dealerArea = document.querySelector('.dealer-area');
				if (dealerArea) {
						const total = dealerArea.querySelector('.hand-total');
						total.textContent = state.dealerTotal === null ? 'Hole card hidden' : `Total ${state.dealerTotal}`;
						dealerArea.querySelector('.cards-row').innerHTML = state.dealerCards.map(cardMarkup).join('') + (state.dealerRevealed ? '' : '<div class="playing-card card-back" aria-label="Hidden dealer card"><span>♠</span></div>');
				}

				document.querySelectorAll('.player-seat').forEach(seat => seat.classList.remove('is-taking-turn'));
			document.querySelector('.dealer-area')?.classList.remove('is-taking-turn');
				const activePlayerName = state.action?.split(' ')[0];
				state.players.forEach(player => {
						const seat = [...document.querySelectorAll('.computer-seat')].find(item => item.dataset.playerName === player.name);
						if (!seat) return;
						if (player.name === activePlayerName) seat.classList.add('is-taking-turn');
						seat.querySelectorAll('.player-hand').forEach(hand => hand.remove());
						player.hands.forEach((hand, index) => {
							const handContainer = document.createElement('div');
							handContainer.className = 'player-hand';
							handContainer.innerHTML = `<div class="hand-heading"><div><p class="eyebrow">HAND${player.hands.length > 1 ? ` ${index + 1}` : ''}</p><span class="hand-total">Total ${hand.total} · practice wager £${Number(hand.wager).toFixed(2)}</span></div></div><div class="cards-row">${hand.cards.map(cardMarkup).join('')}</div>`;
							if (hand.isBust || hand.isSurrendered) {
								const tag = document.createElement('span');
								tag.className = 'hand-tag';
								tag.textContent = hand.isBust ? 'Bust' : 'Surrendered';
								handContainer.querySelector('.hand-heading').append(tag);
							}
							seat.append(handContainer);
						});
				});
				if (state.action?.startsWith('Dealer')) document.querySelector('.dealer-area')?.classList.add('is-taking-turn');

					document.querySelector('.status-card:nth-child(2) strong').textContent = state.runningCount;
					document.querySelector('.status-card:nth-child(3) strong').textContent = Number(state.trueCount).toFixed(1);
					document.querySelector('.status-card:nth-child(4) strong').textContent = state.shoeCardsRemaining;
				const status = document.getElementById('automated-play-status');
				if (status) status.textContent = state.action ? `${state.action}…` : 'The hand is complete.';
				tablePanel.dataset.automatedPlay = String(!state.isComplete);
		};

		const advanceAutomatedPlay = async () => {
				if (!tablePanel || tablePanel.dataset.automatedPlay !== 'true' || !automatedForm) return;
				await new Promise(resolve => setTimeout(resolve, 1200));
				const response = await fetch(automatedForm.action, {
						method: 'POST',
						body: new FormData(automatedForm),
						credentials: 'same-origin',
						headers: { 'X-Requested-With': 'XMLHttpRequest' }
				});
				if (!response.ok) return;
				const state = await response.json();
				updateAutomatedTable(state);
				if (state.isComplete) {
						window.location.reload();
				} else {
						advanceAutomatedPlay();
				}
		};
		advanceAutomatedPlay();

		document.addEventListener('submit', event => {
				if (event.target instanceof HTMLFormElement && event.target.closest('.action-buttons')) {
					sessionStorage.setItem(scrollToActionsKey, 'true');
					document.querySelectorAll('.action-buttons .recommended-action').forEach(button => {
						button.classList.remove('recommended-action');
					});
				}
		});

		if (resultOverlay && resultDialog) {
				const terminalResult = resultOverlay.dataset.terminal === 'true';
				document.body.classList.add('result-open');
				resultDialog.focus({ preventScroll: true });

				const dismissResult = () => {
						if (terminalResult) return;
						resultOverlay.hidden = true;
						resultOverlay.setAttribute('aria-hidden', 'true');
						document.body.classList.remove('result-open');
						document.querySelector('#deal-form button[type="submit"]')?.focus({ preventScroll: true });
				};

				resultOverlay.addEventListener('click', event => {
						if (event.target === resultOverlay || event.target === resultOverlay.querySelector('.result-backdrop') || event.target.closest('[data-dismiss-result]')) {
							dismissResult();
						}
				});

				document.addEventListener('keydown', event => {
						if (resultOverlay.hidden) {
								return;
						}
						if (event.key === 'Escape') {
								event.preventDefault();
								if (!terminalResult) dismissResult();
								return;
						}
						if (event.key === 'Tab') {
								const focusable = [...resultDialog.querySelectorAll('button:not(:disabled), [href], input:not(:disabled), [tabindex]:not([tabindex="-1"])')];
								const first = focusable[0];
								const last = focusable[focusable.length - 1];
								if (event.shiftKey && document.activeElement === first) {
										event.preventDefault();
										last.focus();
								} else if (!event.shiftKey && document.activeElement === last) {
									event.preventDefault();
										first.focus();
								}
						}
				});
		}

		if (!overlay) {
				return;
		}

		document.addEventListener('submit', event => {
				const form = event.target;
				if (!(form instanceof HTMLFormElement) || form.method.toLowerCase() !== 'post') {
						return;
				}

				if (!form.checkValidity()) {
						return;
				}

				if (submissionPending || form.dataset.submitting === 'true') {
						event.preventDefault();
						return;
				}

				submissionPending = true;
				form.dataset.submitting = 'true';
				form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach(button => {
						button.disabled = true;
				});

				overlay.hidden = false;
				overlay.setAttribute('aria-hidden', 'false');
				document.body.setAttribute('aria-busy', 'true');
				document.querySelectorAll('.site-header, .site-main, .site-footer').forEach(element => {
						element.inert = true;
				});
				overlay.querySelector('.busy-dialog')?.focus({ preventScroll: true });
		});
})();
