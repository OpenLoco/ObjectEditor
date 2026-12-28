using Definitions.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;
using System.Security.Cryptography;
using System.Text;

namespace Tests.ExternalAuth;

[TestFixture]
public class HandoffCodeServiceTests
{
	private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
	{
		private DateTimeOffset _now = start;
		public override DateTimeOffset GetUtcNow() => _now;
		public void Advance(TimeSpan delta) => _now = _now.Add(delta);
	}

	private sealed class Fixture : IDisposable
	{
		private readonly SqliteConnection _connection;

		public LocoDbContext Db { get; }
		public FakeTimeProvider Time { get; }
		public HandoffCodeService Service { get; }
		public const ulong UserId = 42;

		public Fixture(ExternalAuthOptions? options = null)
		{
			_connection = new SqliteConnection("DataSource=:memory:");
			_connection.Open();
			var dbOptions = new DbContextOptionsBuilder<LocoDbContext>().UseSqlite(_connection).Options;
			Db = new LocoDbContext(dbOptions);
			_ = Db.Database.EnsureCreatedAsync().GetAwaiter().GetResult();

			_ = Db.Users.Add(new TblUser { Id = UserId, UserName = "handoffuser" });
			_ = Db.SaveChangesAsync().GetAwaiter().GetResult();

			Time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
			Service = new HandoffCodeService(Db, Options.Create(options ?? new ExternalAuthOptions()), Time);
		}

		public void Dispose()
		{
			Db.Dispose();
			_connection.Dispose();
		}
	}

	private const string Purpose = ExternalAuthConstants.LoginFlow;
	private const string ClientId = "objectservice-web";
	private const string Callback = "https://web.example.com/bff/auth/callback";

	[Test]
	public async Task Issue_PersistsOnlyHash_AndConsumeReturnsData()
	{
		using var fixture = new Fixture();

		var code = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		var stored = fixture.Db.IdentityHandoffCodes.Single();
		var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
		using (Assert.EnterMultipleScope())
		{
			Assert.That(code, Is.Not.Null.And.Not.Empty);
			Assert.That(stored.CodeHash, Is.EqualTo(expectedHash));
			Assert.That(stored.CodeHash, Is.Not.EqualTo(code));
			Assert.That(stored.CodeHash, Has.Length.EqualTo(64));
			Assert.That(stored.UserId, Is.EqualTo(Fixture.UserId));
			Assert.That(stored.ClientId, Is.EqualTo(ClientId));
			Assert.That(stored.CallbackUri, Is.EqualTo(Callback));
			Assert.That(stored.ConsumedAtUtc, Is.Null);
		}

		var consumed = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(consumed, Is.Not.Null);
			Assert.That(consumed!.UserId, Is.EqualTo(Fixture.UserId));
			Assert.That(consumed.Purpose, Is.EqualTo(Purpose));
			Assert.That(consumed.ClientId, Is.EqualTo(ClientId));
			Assert.That(consumed.CallbackUri, Is.EqualTo(Callback));
		}
	}

	[Test]
	public async Task Issue_GeneratesUniqueUnpredictableCodes()
	{
		using var fixture = new Fixture();

		var codes = new HashSet<string>();
		for (var i = 0; i < 10; i++)
		{
			_ = codes.Add(await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(codes, Has.Count.EqualTo(10));
			Assert.That(codes.All(c => c.Length >= 40), Is.True);
		}
	}

	[Test]
	public async Task Consume_IsSingleUse()
	{
		using var fixture = new Fixture();
		var code = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		var first = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);
		var second = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(first, Is.Not.Null);
			Assert.That(second, Is.Null);
			// ExecuteUpdate bypasses the change tracker, so re-read the persisted row.
			Assert.That(fixture.Db.IdentityHandoffCodes.AsNoTracking().Single().ConsumedAtUtc, Is.Not.Null);
		}
	}

	[Test]
	public async Task Consume_WrongClient_DoesNotConsumeCode()
	{
		using var fixture = new Fixture();
		var code = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		var wrongClient = await fixture.Service.ConsumeAsync(code, Purpose, "other-client", CancellationToken.None);
		var rightClient = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(wrongClient, Is.Null);
			Assert.That(rightClient, Is.Not.Null);
		}
	}

	[Test]
	public async Task Consume_WrongPurpose_ReturnsNullAndDoesNotConsume()
	{
		using var fixture = new Fixture();
		var code = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		var wrongPurpose = await fixture.Service.ConsumeAsync(code, "other", ClientId, CancellationToken.None);
		var rightPurpose = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(wrongPurpose, Is.Null);
			Assert.That(rightPurpose, Is.Not.Null);
		}
	}

	[Test]
	public async Task Consume_ExpiredCode_ReturnsNull()
	{
		var options = new ExternalAuthOptions { HandoffCodeTtlSeconds = 60 };
		using var fixture = new Fixture(options);
		var code = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		fixture.Time.Advance(TimeSpan.FromSeconds(61));
		var expired = await fixture.Service.ConsumeAsync(code, Purpose, ClientId, CancellationToken.None);

		Assert.That(expired, Is.Null);
	}

	[Test]
	public async Task Consume_LinkTicketUsesLongerTtl()
	{
		var options = new ExternalAuthOptions { HandoffCodeTtlSeconds = 60, LinkTicketTtlSeconds = 120 };
		using var fixture = new Fixture(options);
		var login = await fixture.Service.IssueAsync(Fixture.UserId, ExternalAuthConstants.LoginFlow, ClientId, Callback, CancellationToken.None);
		var link = await fixture.Service.IssueAsync(Fixture.UserId, ExternalAuthConstants.LinkTicketPurpose, ClientId, Callback, CancellationToken.None);

		fixture.Time.Advance(TimeSpan.FromSeconds(90));
		var loginConsumed = await fixture.Service.ConsumeAsync(login, ExternalAuthConstants.LoginFlow, ClientId, CancellationToken.None);
		var linkConsumed = await fixture.Service.ConsumeAsync(link, ExternalAuthConstants.LinkTicketPurpose, ClientId, CancellationToken.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(loginConsumed, Is.Null);
			Assert.That(linkConsumed, Is.Not.Null);
		}
	}

	[Test]
	public async Task Consume_InvalidCodeValues_ReturnNull()
	{
		using var fixture = new Fixture();

		Assert.That(await fixture.Service.ConsumeAsync("", Purpose, ClientId, CancellationToken.None), Is.Null);
		Assert.That(await fixture.Service.ConsumeAsync("   ", Purpose, ClientId, CancellationToken.None), Is.Null);
		Assert.That(await fixture.Service.ConsumeAsync(new string('a', 257), Purpose, ClientId, CancellationToken.None), Is.Null);
		Assert.That(await fixture.Service.ConsumeAsync("unknown-code", Purpose, ClientId, CancellationToken.None), Is.Null);
	}

	[Test]
	public async Task PurgeExpired_RemovesOldExpiredAndConsumedCodesOnly()
	{
		using var fixture = new Fixture();
		var oldCode = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);
		fixture.Time.Advance(TimeSpan.FromSeconds(31));
		var consumedCode = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);
		_ = await fixture.Service.ConsumeAsync(consumedCode, Purpose, ClientId, CancellationToken.None);
		fixture.Time.Advance(TimeSpan.FromSeconds(31));
		var freshCode = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		// Both older codes are expired (or consumed) and more than one hour past their terminal time.
		fixture.Time.Advance(TimeSpan.FromHours(2));
		var stillFresh = await fixture.Service.IssueAsync(Fixture.UserId, Purpose, ClientId, Callback, CancellationToken.None);

		var remaining = fixture.Db.IdentityHandoffCodes.AsNoTracking().Select(c => c.CodeHash).ToList();
		var oldHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(oldCode)));
		var freshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(freshCode)));
		var stillFreshHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stillFresh)));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(remaining, Does.Not.Contain(oldHash));
			Assert.That(remaining, Does.Not.Contain(freshHash));
			Assert.That(remaining, Does.Contain(stillFreshHash));
		}
	}
}
