using System.Text.Json;
using JArvIs.UI.Services;
using JArvIs.UI.ViewModels;
using Xunit;
using FakeServer = JArvIs.Tests.UI.IpcClientTests.FakeServer;

namespace JArvIs.Tests.UI;

public class SettingsViewModelTests : IDisposable
{
	private readonly string _folder = Path.Combine(Path.GetTempPath(), "jarvis-settings-" + Guid.NewGuid().ToString("N"));

	public SettingsViewModelTests() => Directory.CreateDirectory(_folder);

	public void Dispose()
	{
		try { Directory.Delete(_folder, recursive: true); } catch { /* nettoyage au mieux */ }
	}

	private const string TwoModules = """[{"code":"D02","enabled":true},{"code":"D01","enabled":false}]""";

	// Une ligne JSON par message sur le tube.
	private static string Reply(JsonElement request, string payloadJson) =>
		"{\"id\":\"" + request.GetProperty("id").GetString() + "\",\"payload\":"
		+ payloadJson.ReplaceLineEndings("").Trim() + "}";

	private static string ReplyError(JsonElement request, string code) =>
		"{\"id\":\"" + request.GetProperty("id").GetString() + "\",\"error\":\"" + code + "\"}";

	private SettingsViewModel NewViewModel(IpcClient client, string? autonomyFile = null) =>
		new(client, action => action(), autonomyFile ?? Path.Combine(_folder, "absent.json"));

	private static async Task<JsonElement> ExpectAsync(FakeServer server, string type)
	{
		var request = await server.ReadRequestAsync();
		Assert.Equal(type, request.GetProperty("type").GetString());
		return request;
	}

	private static async Task LoadModulesAsync(SettingsViewModel vm, FakeServer server, string json = TwoModules)
	{
		var load = vm.LoadModulesAsync();
		await server.SendAsync(Reply(await ExpectAsync(server, "GetModules"), json));
		await load;
	}

	[Fact]
	public async Task Modules_are_loaded_sorted_with_their_names_and_states()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);

		await LoadModulesAsync(vm, server);

		Assert.Equal(new[] { "D01", "D02" }, vm.Modules.Select(m => m.Code));
		Assert.False(vm.Modules[0].Enabled);
		Assert.True(vm.Modules[1].Enabled);
		Assert.Contains("Analyse de fichiers", vm.Modules[0].Name);
	}

	[Fact]
	public async Task Loading_modules_sends_nothing_to_the_service()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		await LoadModulesAsync(vm, server);

		// La prochaine requête vue par le service doit être celle-ci, pas un SetModule.
		var journal = vm.LoadJournalAsync();
		var request = await ExpectAsync(server, "GetJournal");
		await server.SendAsync(Reply(request, "[]"));
		await journal;
	}

	[Fact]
	public async Task Toggling_a_module_sends_SetModule()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		await LoadModulesAsync(vm, server);

		vm.Modules[1].Enabled = false;   // D02
		var request = await ExpectAsync(server, "SetModule");
		await server.SendAsync(Reply(request, """{"ok":true}"""));

		var payload = request.GetProperty("payload");
		Assert.Equal("D02", payload.GetProperty("code").GetString());
		Assert.False(payload.GetProperty("enabled").GetBoolean());
		await IpcClientTests.WaitUntilAsync(() => vm.ModulesMessage is not null);
		Assert.False(vm.Modules[1].Enabled);
		Assert.Contains("désactivé", vm.ModulesMessage);
	}

	[Fact]
	public async Task A_refused_toggle_puts_the_switch_back_and_explains()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		await LoadModulesAsync(vm, server);

		vm.Modules[1].Enabled = false;
		await server.SendAsync(ReplyError(await ExpectAsync(server, "SetModule"), "admin_required"));

		await IpcClientTests.WaitUntilAsync(() => vm.ModulesMessage is not null);
		Assert.True(vm.Modules[1].Enabled);   // revenu à l'état réel
		Assert.Contains("administrateur", vm.ModulesMessage);
	}

	[Fact]
	public async Task Saving_autonomy_sends_the_thresholds_and_the_mode()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		vm.ObserveBelowText = "30";
		vm.AutoActFromText = "60";

		var save = vm.SaveAutonomyAsync();
		var request = await ExpectAsync(server, "SetAutonomy");
		await server.SendAsync(Reply(request, """{"ok":true}"""));
		await save;

		var payload = request.GetProperty("payload");
		Assert.Equal(30, payload.GetProperty("observeBelow").GetInt32());
		Assert.Equal(60, payload.GetProperty("autoActFrom").GetInt32());
		Assert.True(payload.GetProperty("allowAutoActions").GetBoolean());
		Assert.Contains("Enregistré", vm.AutonomyMessage);
	}

	[Fact]
	public async Task Assistance_mode_sends_allowAutoActions_false()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		vm.SelectedMode = SettingsViewModel.AssistanceMode;

		var save = vm.SaveAutonomyAsync();
		var request = await ExpectAsync(server, "SetAutonomy");
		await server.SendAsync(Reply(request, """{"ok":true}"""));
		await save;

		Assert.False(request.GetProperty("payload").GetProperty("allowAutoActions").GetBoolean());
	}

	[Theory]
	[InlineData("70", "40")]    // observer au-dessus d'agir
	[InlineData("50", "50")]    // égaux
	[InlineData("0", "70")]     // zéro
	[InlineData("40", "101")]   // au-delà de 100
	[InlineData("abc", "70")]   // pas un nombre
	[InlineData("40", "")]      // vide
	public async Task Invalid_thresholds_send_nothing(string observeBelow, string autoActFrom)
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);
		vm.ObserveBelowText = observeBelow;
		vm.AutoActFromText = autoActFrom;

		await vm.SaveAutonomyAsync();
		Assert.NotNull(vm.AutonomyMessage);

		// Une sauvegarde valide ensuite : c'est elle, et seulement elle, que le service reçoit.
		vm.ObserveBelowText = "20";
		vm.AutoActFromText = "80";
		var save = vm.SaveAutonomyAsync();
		var request = await ExpectAsync(server, "SetAutonomy");
		await server.SendAsync(Reply(request, """{"ok":true}"""));
		await save;
		Assert.Equal(20, request.GetProperty("payload").GetProperty("observeBelow").GetInt32());
	}

	[Fact]
	public async Task A_refused_save_shows_the_reason()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);

		var save = vm.SaveAutonomyAsync();
		await server.SendAsync(ReplyError(await ExpectAsync(server, "SetAutonomy"), "admin_required"));
		await save;

		Assert.Contains("administrateur", vm.AutonomyMessage);
	}

	[Fact]
	public void Autonomy_values_are_read_from_the_file()
	{
		var file = Path.Combine(_folder, "autonomy.json");
		File.WriteAllText(file, """{ "observeBelow": 30, "autoActFrom": 60, "allowAutoActions": false }""");

		var vm = new SettingsViewModel(new IpcClient(IpcClient.DefaultPipeName + "-jamais"), action => action(), file);

		Assert.Equal("30", vm.ObserveBelowText);
		Assert.Equal("60", vm.AutoActFromText);
		Assert.Equal(SettingsViewModel.AssistanceMode, vm.SelectedMode);
		Assert.False(vm.AllowAutoActions);
	}

	[Fact]
	public void Defaults_are_shown_when_the_file_is_missing_or_broken()
	{
		var broken = Path.Combine(_folder, "broken.json");
		File.WriteAllText(broken, "{ pas du json");

		foreach (var file in new[] { Path.Combine(_folder, "absent.json"), broken })
		{
			var vm = new SettingsViewModel(new IpcClient(IpcClient.DefaultPipeName + "-jamais"), action => action(), file);
			Assert.Equal("40", vm.ObserveBelowText);
			Assert.Equal("70", vm.AutoActFromText);
			Assert.True(vm.AllowAutoActions);
		}
	}

	[Fact]
	public async Task Journal_without_a_category_omits_it_and_lists_the_entries()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);

		var load = vm.LoadJournalAsync();
		var request = await ExpectAsync(server, "GetJournal");
		await server.SendAsync(Reply(request, """
            [{"id":"11111111-1111-1111-1111-111111111111","timestamp":"2026-12-01T10:00:00+00:00","level":"Warning","category":"Recovery","message":"Tentative échouée","incidentId":null,"dataJson":null}]
            """));
		await load;

		var payload = request.GetProperty("payload");
		Assert.Equal(100, payload.GetProperty("limit").GetInt32());
		Assert.False(payload.TryGetProperty("category", out var ignoredCategory));
		var row = Assert.Single(vm.Journal);
		Assert.Equal("Recovery", row.Category);
		Assert.Equal("Warning", row.Level);
		Assert.False(vm.JournalIsEmpty);
	}

	[Fact]
	public async Task Choosing_a_category_reloads_the_journal_with_that_category()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);

		vm.SelectedCategory = "Decision";
		var request = await ExpectAsync(server, "GetJournal");
		await server.SendAsync(Reply(request, "[]"));

		Assert.Equal("Decision", request.GetProperty("payload").GetProperty("category").GetString());
		await IpcClientTests.WaitUntilAsync(() => vm.JournalIsEmpty);
	}

	[Fact]
	public async Task A_journal_error_shows_the_reason()
	{
		var (server, client) = await IpcClientTests.ConnectAsync();
		await using var _s = server;
		await using var _c = client;
		var vm = NewViewModel(client);

		var load = vm.LoadJournalAsync();
		await server.SendAsync(ReplyError(await ExpectAsync(server, "GetJournal"), "unknown_type"));
		await load;

		Assert.Contains("unknown_type", vm.JournalError);
		Assert.False(vm.JournalIsEmpty);
	}
}