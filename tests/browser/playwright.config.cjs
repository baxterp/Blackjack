const { defineConfig } = require('@playwright/test');

module.exports = defineConfig({
	testDir: '.',
	testMatch: '**/*.spec.cjs',
	fullyParallel: false,
	reporter: 'list',
	use: {
		baseURL: 'http://127.0.0.1:5135',
		browserName: 'chromium',
		launchOptions: { channel: 'msedge' }
	},
	webServer: {
		command: 'dotnet run --project ../../Blackjack.csproj --no-launch-profile --urls http://127.0.0.1:5135',
		url: 'http://127.0.0.1:5135',
		env: {
			ASPNETCORE_ENVIRONMENT: 'Development',
			Blackjack__DeterministicShuffle: 'true'
		},
		reuseExistingServer: !process.env.CI,
		timeout: 120000
	}
});
