using System.Security.Cryptography;
using Microsoft.AspNetCore.Components.Forms;
using SplitTab.Models.Supabase;
using Supabase.Postgrest;

namespace SplitTab.Services;

public record LedgerWorkspaceData(
    LedgerRecord Ledger,
    List<LedgerMemberRecord> Members,
    List<MemberPaymentHandleRecord> Handles,
    List<OneOffExpenseRecord> Expenses,
    List<RecurringSubscriptionRecord> Subscriptions,
    List<RecordedPaymentRecord> RecordedPayments);

public class LedgerService
{
    private const string ProfilePhotosBucket = "profile-photos";
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly Supabase.Client _supabase;
    private bool _initialized;

    public LedgerService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    private async Task EnsureInitializedAsync()
    {
        if (_initialized) return;
        await _supabase.InitializeAsync();
        _initialized = true;
    }

    public static string ExtractLedgerCode(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return string.Empty;
        }

        var trimmed = rawInput.Trim();

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            trimmed = uri.AbsolutePath;
        }
        else
        {
            var queryIndex = trimmed.IndexOfAny(new[] { '?', '#' });
            if (queryIndex >= 0)
            {
                trimmed = trimmed[..queryIndex];
            }
        }

        trimmed = trimmed.TrimEnd('/');
        var lastSlash = trimmed.LastIndexOf('/');
        if (lastSlash >= 0 && lastSlash < trimmed.Length - 1)
        {
            trimmed = trimmed[(lastSlash + 1)..];
        }

        return Uri.UnescapeDataString(trimmed).Trim().ToUpperInvariant();
    }

    private static string GenerateCode()
    {
        Span<char> chars = stackalloc char[5];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return $"ST-{new string(chars)}";
    }

    public async Task<LedgerRecord?> GetLedgerByCodeAsync(string rawCodeOrUrl)
    {
        var code = ExtractLedgerCode(rawCodeOrUrl);
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        await EnsureInitializedAsync();

        var response = await _supabase
            .From<LedgerRecord>()
            .Filter("code", Constants.Operator.ILike, code)
            .Get();

        return response.Models.FirstOrDefault();
    }

    public async Task<LedgerRecord> CreateLedgerAsync(
        string title,
        string currencyCode,
        IEnumerable<string> memberNames)
    {
        await EnsureInitializedAsync();

        var cleanedMembers = memberNames
            .Select(m => m.Trim())
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (cleanedMembers.Count < 2)
        {
            throw new InvalidOperationException("At least 2 members are required to create a ledger.");
        }

        string code = string.Empty;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            var candidate = GenerateCode();
            var existing = await _supabase
                .From<LedgerRecord>()
                .Filter("code", Constants.Operator.ILike, candidate)
                .Get();

            if (existing.Models.Count == 0)
            {
                code = candidate;
                break;
            }
        }

        if (string.IsNullOrEmpty(code))
        {
            code = GenerateCode();
        }

        var ledger = new LedgerRecord
        {
            Id = Guid.NewGuid(),
            Code = code,
            Title = title.Trim(),
            CurrencyCode = string.IsNullOrWhiteSpace(currencyCode)
                ? "PHP"
                : currencyCode.Trim().ToUpperInvariant(),
            CreatedAt = DateTime.UtcNow
        };

        var insertedLedgerResponse = await _supabase
            .From<LedgerRecord>()
            .Insert(ledger);

        var createdLedger = insertedLedgerResponse.Models.FirstOrDefault() ?? ledger;

        var today = DateOnly.FromDateTime(DateTime.Today);
        var memberRecords = cleanedMembers.Select(name => new LedgerMemberRecord
        {
            Id = Guid.NewGuid(),
            LedgerId = createdLedger.Id,
            Name = name,
            AvatarUrl = null,
            JoinedAt = today
        }).ToList();

        await _supabase
            .From<LedgerMemberRecord>()
            .Insert(memberRecords);

        return createdLedger;
    }

    public async Task<LedgerWorkspaceData?> GetWorkspaceByCodeAsync(string rawCodeOrUrl)
    {
        var ledger = await GetLedgerByCodeAsync(rawCodeOrUrl);
        if (ledger is null)
        {
            return null;
        }

        var membersTask = _supabase
            .From<LedgerMemberRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledger.Id.ToString())
            .Order("joined_at", Constants.Ordering.Ascending)
            .Get();

        var expensesTask = _supabase
            .From<OneOffExpenseRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledger.Id.ToString())
            .Order("expense_date", Constants.Ordering.Descending)
            .Get();

        var subscriptionsTask = _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledger.Id.ToString())
            .Order("date_started", Constants.Ordering.Descending)
            .Get();

        var paymentsTask = _supabase
            .From<RecordedPaymentRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledger.Id.ToString())
            .Order("paid_at", Constants.Ordering.Descending)
            .Get();

        await Task.WhenAll(membersTask, expensesTask, subscriptionsTask, paymentsTask);

        var members = membersTask.Result.Models;
        var handles = new List<MemberPaymentHandleRecord>();

        if (members.Count > 0)
        {
            var memberIds = members.Select(m => m.Id.ToString()).ToList();
            var handlesResponse = await _supabase
                .From<MemberPaymentHandleRecord>()
                .Filter("member_id", Constants.Operator.In, memberIds)
                .Get();

            handles = handlesResponse.Models;
        }

        return new LedgerWorkspaceData(
            ledger,
            members,
            handles,
            expensesTask.Result.Models,
            subscriptionsTask.Result.Models,
            paymentsTask.Result.Models);
    }

    public async Task<(LedgerMemberRecord Member, List<MemberPaymentHandleRecord> Handles)> AddMemberAsync(
        Guid ledgerId,
        string name,
        IEnumerable<(string PlatformLabel, string HandleValue)> handles)
    {
        await EnsureInitializedAsync();

        var member = new LedgerMemberRecord
        {
            Id = Guid.NewGuid(),
            LedgerId = ledgerId,
            Name = name.Trim(),
            AvatarUrl = null,
            JoinedAt = DateOnly.FromDateTime(DateTime.Today)
        };

        var memberResp = await _supabase.From<LedgerMemberRecord>().Insert(member);
        var createdMember = memberResp.Models.FirstOrDefault() ?? member;

        var handleRecords = handles
            .Where(h => !string.IsNullOrWhiteSpace(h.PlatformLabel) && !string.IsNullOrWhiteSpace(h.HandleValue))
            .Select(h => new MemberPaymentHandleRecord
            {
                Id = Guid.NewGuid(),
                MemberId = createdMember.Id,
                PlatformLabel = h.PlatformLabel.Trim(),
                HandleValue = h.HandleValue.Trim()
            })
            .ToList();

        if (handleRecords.Count > 0)
        {
            var handlesResp = await _supabase.From<MemberPaymentHandleRecord>().Insert(handleRecords);
            if (handlesResp.Models.Count > 0)
            {
                handleRecords = handlesResp.Models;
            }
        }

        return (createdMember, handleRecords);
    }

    public async Task<List<MemberPaymentHandleRecord>> UpdateMemberAsync(
        LedgerMemberRecord member,
        IEnumerable<(string PlatformLabel, string HandleValue)> handles)
    {
        await EnsureInitializedAsync();

        await _supabase
            .From<LedgerMemberRecord>()
            .Filter("id", Constants.Operator.Equals, member.Id.ToString())
            .Set(m => m.Name, member.Name.Trim())
            .Update();

        await _supabase
            .From<MemberPaymentHandleRecord>()
            .Filter("member_id", Constants.Operator.Equals, member.Id.ToString())
            .Delete();

        var handleRecords = handles
            .Where(h => !string.IsNullOrWhiteSpace(h.PlatformLabel) && !string.IsNullOrWhiteSpace(h.HandleValue))
            .Select(h => new MemberPaymentHandleRecord
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                PlatformLabel = h.PlatformLabel.Trim(),
                HandleValue = h.HandleValue.Trim()
            })
            .ToList();

        if (handleRecords.Count > 0)
        {
            var resp = await _supabase.From<MemberPaymentHandleRecord>().Insert(handleRecords);
            if (resp.Models.Count > 0)
            {
                handleRecords = resp.Models;
            }
        }

        return handleRecords;
    }

    public async Task DeleteMemberAsync(Guid ledgerId, Guid memberId)
    {
        if (ledgerId == Guid.Empty)
        {
            throw new InvalidOperationException("Invalid ledger ID.");
        }

        if (memberId == Guid.Empty)
        {
            throw new InvalidOperationException("Invalid member ID.");
        }

        await EnsureInitializedAsync();

        var expensesTask = _supabase
            .From<OneOffExpenseRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Get();

        var subsTask = _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Get();

        var paymentsTask = _supabase
            .From<RecordedPaymentRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Get();

        await Task.WhenAll(expensesTask, subsTask, paymentsTask);

        var expenses = expensesTask.Result.Models
            .Where(e => e.LedgerId == ledgerId)
            .ToList();
        var subs = subsTask.Result.Models
            .Where(s => s.LedgerId == ledgerId)
            .ToList();
        var payments = paymentsTask.Result.Models
            .Where(p => p.LedgerId == ledgerId)
            .ToList();

        var isExpensePayer = expenses.Any(e => e.PaidByMemberId == memberId);
        var isSubPayer = subs.Any(s => s.PaidByMemberId == memberId);

        if (isExpensePayer || isSubPayer)
        {
            throw new InvalidOperationException(
                "Cannot remove this member because they are listed as the payer on existing expenses or subscriptions. Reassign or delete those records first.");
        }

        // Delete any settlement history rows involving this member in the current ledger
        var memberPaymentIds = payments
            .Where(p => p.FromMemberId == memberId || p.ToMemberId == memberId)
            .Select(p => p.Id.ToString())
            .ToList();

        if (memberPaymentIds.Count > 0)
        {
            await _supabase
                .From<RecordedPaymentRecord>()
                .Filter("id", Constants.Operator.In, memberPaymentIds)
                .Delete();
        }

        // Remove member from participant arrays and custom shares on existing expenses and subscriptions
        foreach (var exp in expenses)
        {
            var removedId = exp.ParticipantMemberIds.Remove(memberId);
            var removedShare = exp.ParticipantShares.Remove(memberId);
            if (removedId || removedShare)
            {
                await _supabase
                    .From<OneOffExpenseRecord>()
                    .Filter("id", Constants.Operator.Equals, exp.Id.ToString())
                    .Set(e => e.ParticipantMemberIds, exp.ParticipantMemberIds)
                    .Set(e => e.ParticipantShares, exp.ParticipantShares)
                    .Update();
            }
        }

        foreach (var sub in subs)
        {
            if (sub.ParticipantMemberIds.Remove(memberId))
            {
                await _supabase
                    .From<RecurringSubscriptionRecord>()
                    .Filter("id", Constants.Operator.Equals, sub.Id.ToString())
                    .Set(s => s.ParticipantMemberIds, sub.ParticipantMemberIds)
                    .Update();
            }
        }

        await _supabase
            .From<MemberPaymentHandleRecord>()
            .Filter("member_id", Constants.Operator.Equals, memberId.ToString())
            .Delete();

        await _supabase
            .From<LedgerMemberRecord>()
            .Filter("id", Constants.Operator.Equals, memberId.ToString())
            .Delete();
    }

    public async Task<string> UploadMemberAvatarAsync(Guid ledgerId, Guid memberId, IBrowserFile file)
    {
        await EnsureInitializedAsync();

        const long maxFileSize = 5 * 1024 * 1024; // 5 MB limit
        await using var stream = file.OpenReadStream(maxFileSize);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        var bytes = ms.ToArray();

        var ext = Path.GetExtension(file.Name);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = file.ContentType switch
            {
                "image/jpeg" => ".jpg",
                "image/webp" => ".webp",
                "image/png" => ".png",
                _ => ".png"
            };
        }

        var normalizedExt = ext.ToLowerInvariant();
        var contentType = !string.IsNullOrWhiteSpace(file.ContentType)
            ? file.ContentType
            : normalizedExt switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                _ => "image/png"
            };

        var storagePath = $"{ledgerId}/{memberId}/{Guid.NewGuid():N}{normalizedExt}";
        var bucket = _supabase.Storage.From(ProfilePhotosBucket);

        await bucket.Upload(bytes, storagePath, new Supabase.Storage.FileOptions
        {
            ContentType = contentType,
            Upsert = true
        });

        var basePublicUrl = bucket.GetPublicUrl(storagePath);
        var separator = basePublicUrl.Contains('?') ? '&' : '?';
        var publicUrl = $"{basePublicUrl}{separator}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";

        await _supabase
            .From<LedgerMemberRecord>()
            .Filter("id", Constants.Operator.Equals, memberId.ToString())
            .Set(m => m.AvatarUrl!, publicUrl)
            .Update();

        return publicUrl;
    }

    public async Task<OneOffExpenseRecord> AddExpenseAsync(OneOffExpenseRecord expense)
    {
        await EnsureInitializedAsync();
        if (expense.Id == Guid.Empty) expense.Id = Guid.NewGuid();
        var resp = await _supabase.From<OneOffExpenseRecord>().Insert(expense);
        return resp.Models.FirstOrDefault() ?? expense;
    }

    public async Task<OneOffExpenseRecord> UpdateExpenseAsync(OneOffExpenseRecord expense)
    {
        await EnsureInitializedAsync();
        var resp = await _supabase
            .From<OneOffExpenseRecord>()
            .Filter("id", Constants.Operator.Equals, expense.Id.ToString())
            .Set(e => e.PaidByMemberId, expense.PaidByMemberId)
            .Set(e => e.Description, expense.Description)
            .Set(e => e.TotalPaid, expense.TotalPaid)
            .Set(e => e.ExpenseDate, expense.ExpenseDate)
            .Set(e => e.Note, expense.Note)
            .Set(e => e.SplitMode, expense.SplitMode)
            .Set(e => e.ParticipantMemberIds, expense.ParticipantMemberIds)
            .Set(e => e.ParticipantShares, expense.ParticipantShares)
            .Update();

        return resp.Models.FirstOrDefault() ?? expense;
    }

    public async Task DeleteExpenseAsync(Guid expenseId)
    {
        await EnsureInitializedAsync();
        await _supabase
            .From<OneOffExpenseRecord>()
            .Filter("id", Constants.Operator.Equals, expenseId.ToString())
            .Delete();
    }

    public async Task<RecurringSubscriptionRecord> AddSubscriptionAsync(RecurringSubscriptionRecord sub)
    {
        await EnsureInitializedAsync();
        if (sub.Id == Guid.Empty) sub.Id = Guid.NewGuid();
        var resp = await _supabase.From<RecurringSubscriptionRecord>().Insert(sub);
        return resp.Models.FirstOrDefault() ?? sub;
    }

    public async Task<RecurringSubscriptionRecord> UpdateSubscriptionAsync(RecurringSubscriptionRecord sub)
    {
        await EnsureInitializedAsync();
        var resp = await _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("id", Constants.Operator.Equals, sub.Id.ToString())
            .Set(s => s.PaidByMemberId, sub.PaidByMemberId)
            .Set(s => s.ServiceName, sub.ServiceName)
            .Set(s => s.PerCycleAmount, sub.PerCycleAmount)
            .Set(s => s.BillingCadence, sub.BillingCadence)
            .Set(s => s.DateStarted, sub.DateStarted)
            .Set(s => s.CyclesElapsed, sub.CyclesElapsed)
            .Set(s => s.IsPaused, sub.IsPaused)
            .Set(s => s.ParticipantMemberIds, sub.ParticipantMemberIds)
            .Update();

        return resp.Models.FirstOrDefault() ?? sub;
    }

    public async Task ToggleSubscriptionPauseAsync(Guid subId, bool isPaused)
    {
        await EnsureInitializedAsync();
        await _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("id", Constants.Operator.Equals, subId.ToString())
            .Set(s => s.IsPaused, isPaused)
            .Update();
    }

    public async Task DeleteSubscriptionAsync(Guid subId)
    {
        await EnsureInitializedAsync();
        await _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("id", Constants.Operator.Equals, subId.ToString())
            .Delete();
    }

    public async Task<RecordedPaymentRecord> RecordPaymentAsync(RecordedPaymentRecord payment)
    {
        await EnsureInitializedAsync();
        if (payment.Id == Guid.Empty) payment.Id = Guid.NewGuid();
        if (payment.PaidAt == default) payment.PaidAt = DateTime.UtcNow;
        var resp = await _supabase.From<RecordedPaymentRecord>().Insert(payment);
        return resp.Models.FirstOrDefault() ?? payment;
    }

    public async Task DeleteRecordedPaymentAsync(Guid paymentId)
    {
        await EnsureInitializedAsync();
        await _supabase
            .From<RecordedPaymentRecord>()
            .Filter("id", Constants.Operator.Equals, paymentId.ToString())
            .Delete();
    }

    public async Task DeleteLedgerAsync(Guid ledgerId)
    {
        await EnsureInitializedAsync();

        var membersResp = await _supabase
            .From<LedgerMemberRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Get();

        var memberIds = membersResp.Models.Select(m => m.Id.ToString()).ToList();
        if (memberIds.Count > 0)
        {
            await _supabase
                .From<MemberPaymentHandleRecord>()
                .Filter("member_id", Constants.Operator.In, memberIds)
                .Delete();
        }

        await _supabase
            .From<RecordedPaymentRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Delete();

        await _supabase
            .From<OneOffExpenseRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Delete();

        await _supabase
            .From<RecurringSubscriptionRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Delete();

        await _supabase
            .From<LedgerMemberRecord>()
            .Filter("ledger_id", Constants.Operator.Equals, ledgerId.ToString())
            .Delete();

        await _supabase
            .From<LedgerRecord>()
            .Filter("id", Constants.Operator.Equals, ledgerId.ToString())
            .Delete();
    }
}
