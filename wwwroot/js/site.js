(() => {
		const overlay = document.getElementById('busy-overlay');
		let submissionPending = false;
		const resultOverlay = document.getElementById('result-overlay');
		const resultDialog = resultOverlay?.querySelector('.result-dialog');

		document.addEventListener('submit', event => {
				if (event.target instanceof HTMLFormElement && event.target.closest('.action-buttons')) {
					document.querySelectorAll('.action-buttons .recommended-action').forEach(button => {
						button.classList.remove('recommended-action');
					});
				}
		});

		if (resultOverlay && resultDialog) {
				document.body.classList.add('result-open');
				resultDialog.focus({ preventScroll: true });

				const dismissResult = () => {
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
								dismissResult();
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
