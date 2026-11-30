using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace SplitTab.Components.Pages;

public partial class Ledger
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Parameter]
    public string LedgerId { get; set; } = string.Empty;

    [SupplyParameterFromQuery(Name = "title")]
    public string? QueryTitle { get; set; }

    [SupplyParameterFromQuery(Name = "currency")]
    public string? QueryCurrency { get; set; }

    [SupplyParameterFromQuery(Name = "members")]
    public string? QueryMembers { get; set; }

    // Navigation & Copy Feedback State
    private string ActiveSection { get; set; } = "Ledger";
    private bool LinkCopied { get; set; }
    private string? CopiedHandleKey { get; set; }

    // Core Ledger Metadata
    private string DisplayLedgerId { get; set; } = "ST-8492A";
    private string LedgerTitle { get; set; } = "Weekend Roadtrip";
    private string CurrencyCode { get; set; } = "PHP";
    private DateOnly LedgerCreatedDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(-5));
    private List<string> Members { get; set; } = new();

    // Models
    private record PaymentHandle(string Label, string Value);

    private class EditableHandleItem
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    private class MemberProfileItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public DateOnly DateJoined { get; set; } = DateOnly.FromDateTime(DateTime.Today);
        public string? AvatarDataUrl { get; set; }
    }

    private class OneOffExpenseItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Description { get; set; } = string.Empty;
        public decimal TotalPaid { get; set; }
        public string PaidBy { get; set; } = string.Empty;
        public DateOnly Date { get; set; }
        public string Note { get; set; } = string.Empty;
        public string SplitMode { get; set; } = "Equal";
        public List<string> Participants { get; set; } = new();
    }

    private class RecurringSubscriptionItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ServiceName { get; set; } = string.Empty;
        public decimal PerCycleAmount { get; set; }
        public string PaidBy { get; set; } = string.Empty;
        public string BillingCadence { get; set; } = "Month";
        public DateOnly DateStarted { get; set; }
        public int CyclesElapsed { get; set; } = 1;
        public bool IsPaused { get; set; }
        public List<string> Participants { get; set; } = new();

        public DateOnly NextPaymentDate =>
            BillingCadence == "Weekly"
                ? DateStarted.AddDays(7 * CyclesElapsed)
                : DateStarted.AddMonths(CyclesElapsed);
    }

    private record RecordedPayment(Guid Id, string FromMember, string ToMember, decimal Amount, DateTime PaidAt);
    private record TransferSuggestion(Guid Id, string FromMember, string ToMember, decimal Amount);
    private record MemberBalanceRow(string Member, decimal Paid, decimal Share, decimal Net);

    // Ledger Data Collections
    private List<MemberProfileItem> MemberProfiles { get; } = new();
    private List<OneOffExpenseItem> Expenses { get; set; } = new();
    private List<RecurringSubscriptionItem> Subscriptions { get; set; } = new();
    private List<RecordedPayment> RecordedPayments { get; } = new();
    private Dictionary<string, List<PaymentHandle>> MemberHandles { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Filter & Search States
    private readonly string[] SplitFilterOptions = { "All", "Equal", "Exact", "%" };
    private string SelectedExpenseFilter { get; set; } = "All";
    private string MemberSearchQuery { get; set; } = string.Empty;
    private string SelectedHandleFilter { get; set; } = "All";
    private string HistorySearchQuery { get; set; } = string.Empty;

    // Modal States
    private bool IsEditExpenseModalOpen { get; set; }
    private bool IsEditSubscriptionModalOpen { get; set; }
    private bool IsRecordPaymentModalOpen { get; set; }
    private bool IsMemberFormModalOpen { get; set; }
    private bool IsDeleteMemberModalOpen { get; set; }
    private bool IsAnyModalOpen =>
        IsEditExpenseModalOpen ||
        IsEditSubscriptionModalOpen ||
        IsRecordPaymentModalOpen ||
        IsMemberFormModalOpen ||
        IsDeleteMemberModalOpen;
    private string ModalError { get; set; } = string.Empty;

    // Member Add/Edit & Delete Modal State
    private bool IsAddingNewMember { get; set; }
    private Guid EditingMemberId { get; set; }
    private string MemberFormName { get; set; } = string.Empty;
    private List<EditableHandleItem> MemberFormHandles { get; set; } = new();
    private MemberProfileItem? MemberPendingDeletion { get; set; }

    // Edit One-Off Expense Form Fields
    private Guid EditingExpenseId { get; set; }
    private string EditExpenseDescription { get; set; } = string.Empty;
    private decimal EditExpenseTotalPaid { get; set; }
    private string EditExpensePaidBy { get; set; } = string.Empty;
    private DateOnly EditExpenseDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    private string EditExpenseNote { get; set; } = string.Empty;
    private string EditExpenseSplitMode { get; set; } = "Equal";
    private HashSet<string> EditExpenseParticipants { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Edit Subscription Form Fields
    private Guid EditingSubId { get; set; }
    private string EditSubServiceName { get; set; } = string.Empty;
    private decimal EditSubPerCycleAmount { get; set; }
    private string EditSubPaidBy { get; set; } = string.Empty;
    private string EditSubCadence { get; set; } = "Month";
    private DateOnly EditSubDateStarted { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    private HashSet<string> EditSubParticipants { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Record Payment Form Fields
    private string PaymentFromMember { get; set; } = string.Empty;
    private string PaymentToMember { get; set; } = string.Empty;
    private decimal PaymentAmount { get; set; }

    private string CurrencySymbol => CurrencyCode switch
    {
        "PHP" => "₱",
        "USD" => "$",
        "EUR" => "€",
        "GBP" => "£",
        "JPY" => "¥",
        "SGD" => "S$",
        "AUD" => "A$",
        _ => "₱"
    };

    private IEnumerable<string> AvailableHandlePlatforms =>
        MemberHandles.Values
            .SelectMany(list => list.Select(h => h.Label))
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(label => label);

    private IEnumerable<MemberProfileItem> FilteredMemberProfiles
    {
        get
        {
            IEnumerable<MemberProfileItem> query = MemberProfiles;

            if (!string.IsNullOrWhiteSpace(SelectedHandleFilter) &&
                !string.Equals(SelectedHandleFilter, "All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(p =>
                    GetMemberHandles(p.Name).Any(h =>
                        string.Equals(h.Label, SelectedHandleFilter, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(MemberSearchQuery))
            {
                var term = MemberSearchQuery.Trim();
                query = query.Where(p =>
                    p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    GetMemberHandles(p.Name).Any(h =>
                        h.Label.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        h.Value.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            return query;
        }
    }

    private IEnumerable<RecordedPayment> FilteredRecordedPayments
    {
        get
        {
            IEnumerable<RecordedPayment> query = RecordedPayments
                .OrderByDescending(p => p.PaidAt);

            if (!string.IsNullOrWhiteSpace(HistorySearchQuery))
            {
                var term = HistorySearchQuery.Trim();
                query = query.Where(p =>
                    p.FromMember.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.ToMember.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.Amount.ToString("N2").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.PaidAt.ToString("MMM dd, yyyy").Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return query;
        }
    }

    private IEnumerable<OneOffExpenseItem> FilteredExpenses =>
        SelectedExpenseFilter == "All"
            ? Expenses
            : Expenses.Where(e => string.Equals(e.SplitMode, SelectedExpenseFilter, StringComparison.OrdinalIgnoreCase));

    private decimal TotalOneOffBills => Expenses.Sum(e => e.TotalPaid);

    private decimal TotalAccruedSubscriptions =>
        Subscriptions.Sum(s => s.PerCycleAmount * Math.Max(1, s.CyclesElapsed));

    private decimal TotalGroupSpend => TotalOneOffBills + TotalAccruedSubscriptions;

    private List<MemberBalanceRow> ComputedMemberBalances
    {
        get
        {
            var paidMap = Members.ToDictionary(m => m, _ => 0m, StringComparer.OrdinalIgnoreCase);
            var shareMap = Members.ToDictionary(m => m, _ => 0m, StringComparer.OrdinalIgnoreCase);

            foreach (var exp in Expenses)
            {
                if (paidMap.ContainsKey(exp.PaidBy))
                {
                    paidMap[exp.PaidBy] += exp.TotalPaid;
                }

                var activeParticipants = exp.Participants.Where(shareMap.ContainsKey).ToList();
                if (activeParticipants.Count > 0)
                {
                    var splitShare = exp.TotalPaid / activeParticipants.Count;
                    foreach (var p in activeParticipants)
                    {
                        shareMap[p] += splitShare;
                    }
                }
            }

            foreach (var sub in Subscriptions)
            {
                var accrued = sub.PerCycleAmount * Math.Max(1, sub.CyclesElapsed);
                if (paidMap.ContainsKey(sub.PaidBy))
                {
                    paidMap[sub.PaidBy] += accrued;
                }

                var subParticipants = (sub.Participants.Count > 0 ? sub.Participants : Members)
                    .Where(shareMap.ContainsKey)
                    .ToList();

                if (subParticipants.Count > 0)
                {
                    var subShare = accrued / subParticipants.Count;
                    foreach (var m in subParticipants)
                    {
                        shareMap[m] += subShare;
                    }
                }
            }

            var settlementNetAdjust = Members.ToDictionary(m => m, _ => 0m, StringComparer.OrdinalIgnoreCase);
            foreach (var payment in RecordedPayments)
            {
                if (settlementNetAdjust.ContainsKey(payment.FromMember))
                {
                    settlementNetAdjust[payment.FromMember] += payment.Amount;
                }

                if (settlementNetAdjust.ContainsKey(payment.ToMember))
                {
                    settlementNetAdjust[payment.ToMember] -= payment.Amount;
                }
            }

            return Members.Select(m =>
            {
                var paid = Math.Round(paidMap[m], 2);
                var share = Math.Round(shareMap[m], 2);
                var net = Math.Round((paid - share) + settlementNetAdjust[m], 2);
                return new MemberBalanceRow(m, paid, share, net);
            }).ToList();
        }
    }

    private List<TransferSuggestion> SuggestedTransfers
    {
        get
        {
            var balances = ComputedMemberBalances;
            var debtors = balances
                .Where(b => b.Net < -0.01m)
                .Select(b => (Member: b.Member, Amount: Math.Abs(b.Net)))
                .OrderByDescending(x => x.Amount)
                .ToList();

            var creditors = balances
                .Where(b => b.Net > 0.01m)
                .Select(b => (Member: b.Member, Amount: b.Net))
                .OrderByDescending(x => x.Amount)
                .ToList();

            var transfers = new List<TransferSuggestion>();
            int d = 0, c = 0;

            while (d < debtors.Count && c < creditors.Count)
            {
                var transferAmt = Math.Min(debtors[d].Amount, creditors[c].Amount);
                if (transferAmt >= 0.01m)
                {
                    transfers.Add(new TransferSuggestion(
                        Guid.NewGuid(),
                        debtors[d].Member,
                        creditors[c].Member,
                        Math.Round(transferAmt, 2)));
                }

                debtors[d] = (debtors[d].Member, debtors[d].Amount - transferAmt);
                creditors[c] = (creditors[c].Member, creditors[c].Amount - transferAmt);

                if (debtors[d].Amount <= 0.01m) d++;
                if (creditors[c].Amount <= 0.01m) c++;
            }

            return transfers;
        }
    }

    private int RemainingTransfersCount => SuggestedTransfers.Count;

    protected override void OnParametersSet()
    {
        DisplayLedgerId = string.Equals(LedgerId, "new", StringComparison.OrdinalIgnoreCase)
            ? "ST-2026X"
            : LedgerId;

        if (!string.IsNullOrWhiteSpace(QueryTitle))
        {
            LedgerTitle = QueryTitle;
        }

        if (!string.IsNullOrWhiteSpace(QueryCurrency))
        {
            CurrencyCode = QueryCurrency.ToUpperInvariant();
        }

        if (!string.IsNullOrWhiteSpace(QueryMembers) && MemberProfiles.Count == 0)
        {
            var parsed = QueryMembers
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (parsed.Count >= 2)
            {
                Members = parsed;
            }
        }

        if (Members.Count == 0 && MemberProfiles.Count == 0)
        {
            Members = new List<string> { "Alex Rivera", "Sam Santos", "Jamie Cruz", "Taylor Lim" };
        }

        SyncMemberProfiles();
        SeedHandlesForMembers();

        if (Expenses.Count == 0 && Subscriptions.Count == 0)
        {
            SeedSampleData();
        }
    }

    private void SyncMemberProfiles()
    {
        for (int i = 0; i < Members.Count; i++)
        {
            var memberName = Members[i];
            if (!MemberProfiles.Any(p => string.Equals(p.Name, memberName, StringComparison.OrdinalIgnoreCase)))
            {
                MemberProfiles.Add(new MemberProfileItem
                {
                    Name = memberName,
                    DateJoined = DateOnly.FromDateTime(DateTime.Today.AddDays(-(Members.Count - i + 2)))
                });
            }
        }
    }

    private void SeedHandlesForMembers()
    {
        foreach (var member in Members)
        {
            if (!MemberHandles.ContainsKey(member))
            {
                var slug = member.ToLowerInvariant().Replace(" ", ".");
                MemberHandles[member] = new List<PaymentHandle>
                {
                    new("GCash", "0917-555-0194"),
                    new("Maya", $"@{slug}")
                };
            }
        }
    }

    private void SeedSampleData()
    {
        var m0 = Members[0];
        var m1 = Members[1];
        var m2 = Members.Count > 2 ? Members[2] : m0;

        Expenses = new List<OneOffExpenseItem>
        {
            new()
            {
                Description = "Airbnb Villa Accommodation",
                TotalPaid = 8400m,
                PaidBy = m0,
                Date = DateOnly.FromDateTime(DateTime.Today.AddDays(-3)),
                Note = "2 nights stay including cleaning fee",
                SplitMode = "Equal",
                Participants = new List<string>(Members)
            },
            new()
            {
                Description = "Seafood Dinner & Drinks",
                TotalPaid = 2750m,
                PaidBy = m1,
                Date = DateOnly.FromDateTime(DateTime.Today.AddDays(-2)),
                Note = "Excluded member who arrived late",
                SplitMode = "Exact",
                Participants = Members.Take(Math.Max(2, Members.Count - 1)).ToList()
            },
            new()
            {
                Description = "Van Rental & Toll Fees",
                TotalPaid = 3200m,
                PaidBy = m2,
                Date = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)),
                Note = string.Empty,
                SplitMode = "%",
                Participants = new List<string>(Members)
            }
        };

        Subscriptions = new List<RecurringSubscriptionItem>
        {
            new()
            {
                ServiceName = "Spotify Family Plan",
                PerCycleAmount = 239m,
                PaidBy = m0,
                BillingCadence = "Month",
                DateStarted = DateOnly.FromDateTime(DateTime.Today.AddMonths(-2)),
                CyclesElapsed = 2,
                IsPaused = false,
                Participants = new List<string>(Members)
            },
            new()
            {
                ServiceName = "Cloud Storage 2TB",
                PerCycleAmount = 499m,
                PaidBy = m1,
                BillingCadence = "Month",
                DateStarted = DateOnly.FromDateTime(DateTime.Today.AddMonths(-1)),
                CyclesElapsed = 1,
                IsPaused = false,
                Participants = new List<string>(Members)
            }
        };
    }

    private List<PaymentHandle> GetMemberHandles(string member) =>
        MemberHandles.TryGetValue(member, out var list) ? list : new List<PaymentHandle>();

    private void SetSection(string section)
    {
        ActiveSection = section;
    }

    private async Task CopyLedgerLink()
    {
        try
        {
            await JS.InvokeVoidAsync("splitTabLedger.copyText", Navigation.Uri);
            LinkCopied = true;
            StateHasChanged();
            await Task.Delay(2000);
            LinkCopied = false;
        }
        catch (JSException)
        {
            LinkCopied = true;
        }
    }

    private async Task CopyHandleAsync(string key, string value)
    {
        try
        {
            await JS.InvokeVoidAsync("splitTabLedger.copyText", value);
            CopiedHandleKey = key;
            StateHasChanged();
            await Task.Delay(1800);
            if (CopiedHandleKey == key)
            {
                CopiedHandleKey = null;
            }
        }
        catch (JSException)
        {
            CopiedHandleKey = key;
        }
    }

    private void MarkTransferPaid(TransferSuggestion transfer)
    {
        RecordedPayments.Add(new RecordedPayment(
            Guid.NewGuid(),
            transfer.FromMember,
            transfer.ToMember,
            transfer.Amount,
            DateTime.Now));
    }

    private void RemoveRecordedPayment(Guid id)
    {
        RecordedPayments.RemoveAll(p => p.Id == id);
    }

    // =========================================
    // MEMBERS DIRECTORY ACTIONS (AVATAR, ADD, EDIT, DELETE)
    // =========================================
    private async Task HandleAvatarUploadAsync(MemberProfileItem profile, InputFileChangeEventArgs e)
    {
        var file = e.File;
        if (file is null) return;

        const long maxFileSize = 2 * 1024 * 1024; // 2 MB limit
        await using var stream = file.OpenReadStream(maxFileSize);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        var base64 = Convert.ToBase64String(ms.ToArray());
        profile.AvatarDataUrl = $"data:{file.ContentType};base64,{base64}";
    }

    private void OpenAddMemberModal()
    {
        ModalError = string.Empty;
        IsAddingNewMember = true;
        EditingMemberId = Guid.Empty;
        MemberFormName = string.Empty;
        MemberFormHandles = new List<EditableHandleItem>
        {
            new() { Label = "GCash", Value = string.Empty }
        };
        IsMemberFormModalOpen = true;
    }

    private void OpenEditMemberModal(MemberProfileItem profile)
    {
        ModalError = string.Empty;
        IsAddingNewMember = false;
        EditingMemberId = profile.Id;
        MemberFormName = profile.Name;
        MemberFormHandles = GetMemberHandles(profile.Name)
            .Select(h => new EditableHandleItem { Label = h.Label, Value = h.Value })
            .ToList();

        if (MemberFormHandles.Count == 0)
        {
            MemberFormHandles.Add(new EditableHandleItem { Label = "GCash", Value = string.Empty });
        }

        IsMemberFormModalOpen = true;
    }

    private void AddMemberHandleRow()
    {
        MemberFormHandles.Add(new EditableHandleItem());
    }

    private void RemoveMemberHandleRow(int index)
    {
        if (index >= 0 && index < MemberFormHandles.Count)
        {
            MemberFormHandles.RemoveAt(index);
        }
    }

    private void SaveMemberForm()
    {
        var trimmedName = MemberFormName.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            ModalError = "Member name is required.";
            return;
        }

        var cleanedHandles = MemberFormHandles
            .Where(h => !string.IsNullOrWhiteSpace(h.Label) && !string.IsNullOrWhiteSpace(h.Value))
            .Select(h => new PaymentHandle(h.Label.Trim(), h.Value.Trim()))
            .ToList();

        if (IsAddingNewMember)
        {
            if (Members.Any(m => string.Equals(m, trimmedName, StringComparison.OrdinalIgnoreCase)))
            {
                ModalError = "A member with that name already exists.";
                return;
            }

            Members.Add(trimmedName);
            MemberProfiles.Add(new MemberProfileItem
            {
                Name = trimmedName,
                DateJoined = DateOnly.FromDateTime(DateTime.Today)
            });
            MemberHandles[trimmedName] = cleanedHandles;
        }
        else
        {
            var profile = MemberProfiles.FirstOrDefault(p => p.Id == EditingMemberId);
            if (profile is null)
            {
                CloseModals();
                return;
            }

            var oldName = profile.Name;
            if (!string.Equals(oldName, trimmedName, StringComparison.OrdinalIgnoreCase) &&
                Members.Any(m => string.Equals(m, trimmedName, StringComparison.OrdinalIgnoreCase)))
            {
                ModalError = "Another member already uses that name.";
                return;
            }

            // Rename across Members list, expenses, subscriptions, and handles
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i], oldName, StringComparison.OrdinalIgnoreCase))
                {
                    Members[i] = trimmedName;
                }
            }

            foreach (var exp in Expenses)
            {
                if (string.Equals(exp.PaidBy, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    exp.PaidBy = trimmedName;
                }

                for (int i = 0; i < exp.Participants.Count; i++)
                {
                    if (string.Equals(exp.Participants[i], oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        exp.Participants[i] = trimmedName;
                    }
                }
            }

            foreach (var sub in Subscriptions)
            {
                if (string.Equals(sub.PaidBy, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    sub.PaidBy = trimmedName;
                }

                for (int i = 0; i < sub.Participants.Count; i++)
                {
                    if (string.Equals(sub.Participants[i], oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        sub.Participants[i] = trimmedName;
                    }
                }
            }

            if (!string.Equals(oldName, trimmedName, StringComparison.OrdinalIgnoreCase))
            {
                MemberHandles.Remove(oldName);
            }

            profile.Name = trimmedName;
            MemberHandles[trimmedName] = cleanedHandles;
        }

        CloseModals();
    }

    private void OpenDeleteMemberModal(MemberProfileItem profile)
    {
        ModalError = string.Empty;
        MemberPendingDeletion = profile;
        IsDeleteMemberModalOpen = true;
    }

    private void ConfirmDeleteMember()
    {
        if (MemberPendingDeletion is null)
        {
            CloseModals();
            return;
        }

        if (Members.Count <= 2)
        {
            ModalError = "A ledger must have at least 2 members.";
            return;
        }

        var targetName = MemberPendingDeletion.Name;
        Members.RemoveAll(m => string.Equals(m, targetName, StringComparison.OrdinalIgnoreCase));
        MemberProfiles.RemoveAll(p => p.Id == MemberPendingDeletion.Id);
        MemberHandles.Remove(targetName);

        foreach (var exp in Expenses)
        {
            exp.Participants.RemoveAll(p => string.Equals(p, targetName, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var sub in Subscriptions)
        {
            sub.Participants.RemoveAll(p => string.Equals(p, targetName, StringComparison.OrdinalIgnoreCase));
        }

        CloseModals();
    }

    // Record Payment Modal
    private void OpenRecordPaymentModal()
    {
        ModalError = string.Empty;
        PaymentFromMember = Members.FirstOrDefault() ?? string.Empty;
        PaymentToMember = Members.Skip(1).FirstOrDefault() ?? PaymentFromMember;
        PaymentAmount = 0m;
        IsRecordPaymentModalOpen = true;
    }

    private void SaveRecordedPayment()
    {
        if (string.Equals(PaymentFromMember, PaymentToMember, StringComparison.OrdinalIgnoreCase))
        {
            ModalError = "Payer and recipient must be different members.";
            return;
        }

        if (PaymentAmount <= 0)
        {
            ModalError = "Enter a payment amount greater than zero.";
            return;
        }

        RecordedPayments.Add(new RecordedPayment(
            Guid.NewGuid(),
            PaymentFromMember,
            PaymentToMember,
            Math.Round(PaymentAmount, 2),
            DateTime.Now));
        CloseModals();
    }

    // Edit One-Off Expense Modal
    private void OpenEditExpenseModal(OneOffExpenseItem item)
    {
        ModalError = string.Empty;
        EditingExpenseId = item.Id;
        EditExpenseDescription = item.Description;
        EditExpenseTotalPaid = item.TotalPaid;
        EditExpensePaidBy = item.PaidBy;
        EditExpenseDate = item.Date;
        EditExpenseNote = item.Note;
        EditExpenseSplitMode = item.SplitMode;
        EditExpenseParticipants = new HashSet<string>(item.Participants, StringComparer.OrdinalIgnoreCase);
        IsEditExpenseModalOpen = true;
    }

    private void ToggleExpenseParticipant(string member, bool isChecked)
    {
        if (isChecked)
        {
            EditExpenseParticipants.Add(member);
        }
        else
        {
            EditExpenseParticipants.Remove(member);
        }
    }

    private decimal GetExpenseMemberCalculatedShare(string member)
    {
        if (!EditExpenseParticipants.Contains(member) || EditExpenseParticipants.Count == 0 || EditExpenseTotalPaid <= 0)
        {
            return 0m;
        }

        return Math.Round(EditExpenseTotalPaid / EditExpenseParticipants.Count, 2);
    }

    private void SaveExpenseEdit()
    {
        if (string.IsNullOrWhiteSpace(EditExpenseDescription))
        {
            ModalError = "Description is required.";
            return;
        }

        if (EditExpenseTotalPaid <= 0)
        {
            ModalError = "Total paid must be greater than zero.";
            return;
        }

        if (EditExpenseParticipants.Count == 0)
        {
            ModalError = "Select at least one member involved in this expense.";
            return;
        }

        var target = Expenses.FirstOrDefault(e => e.Id == EditingExpenseId);
        if (target is not null)
        {
            target.Description = EditExpenseDescription.Trim();
            target.TotalPaid = Math.Round(EditExpenseTotalPaid, 2);
            target.PaidBy = EditExpensePaidBy;
            target.Date = EditExpenseDate;
            target.Note = EditExpenseNote.Trim();
            target.SplitMode = EditExpenseSplitMode;
            target.Participants = Members.Where(m => EditExpenseParticipants.Contains(m)).ToList();
        }

        CloseModals();
    }

    private void RemoveExpense(Guid id)
    {
        Expenses.RemoveAll(e => e.Id == id);
    }

    // Edit Recurring Subscription Modal
    private void OpenEditSubscriptionModal(RecurringSubscriptionItem sub)
    {
        ModalError = string.Empty;
        EditingSubId = sub.Id;
        EditSubServiceName = sub.ServiceName;
        EditSubPerCycleAmount = sub.PerCycleAmount;
        EditSubPaidBy = sub.PaidBy;
        EditSubCadence = sub.BillingCadence;
        EditSubDateStarted = sub.DateStarted;
        var activeList = sub.Participants.Count > 0 ? sub.Participants : Members;
        EditSubParticipants = new HashSet<string>(activeList, StringComparer.OrdinalIgnoreCase);
        IsEditSubscriptionModalOpen = true;
    }

    private void ToggleSubscriptionParticipant(string member, bool isChecked)
    {
        if (isChecked)
        {
            EditSubParticipants.Add(member);
        }
        else
        {
            EditSubParticipants.Remove(member);
        }
    }

    private decimal GetSubscriptionMemberCalculatedShare(string member)
    {
        if (!EditSubParticipants.Contains(member) || EditSubParticipants.Count == 0 || EditSubPerCycleAmount <= 0)
        {
            return 0m;
        }

        return Math.Round(EditSubPerCycleAmount / EditSubParticipants.Count, 2);
    }

    private void SaveSubscriptionEdit()
    {
        if (string.IsNullOrWhiteSpace(EditSubServiceName))
        {
            ModalError = "Service Name is required.";
            return;
        }

        if (EditSubPerCycleAmount <= 0)
        {
            ModalError = "Per cycle amount must be greater than zero.";
            return;
        }

        if (EditSubParticipants.Count == 0)
        {
            ModalError = "Select at least one member involved in this subscription.";
            return;
        }

        var target = Subscriptions.FirstOrDefault(s => s.Id == EditingSubId);
        if (target is not null)
        {
            target.ServiceName = EditSubServiceName.Trim();
            target.PerCycleAmount = Math.Round(EditSubPerCycleAmount, 2);
            target.PaidBy = EditSubPaidBy;
            target.BillingCadence = EditSubCadence;
            target.DateStarted = EditSubDateStarted;
            target.Participants = Members.Where(m => EditSubParticipants.Contains(m)).ToList();
        }

        CloseModals();
    }

    private void ToggleSubscriptionPause(RecurringSubscriptionItem sub)
    {
        sub.IsPaused = !sub.IsPaused;
    }

    private void RemoveSubscription(Guid id)
    {
        Subscriptions.RemoveAll(s => s.Id == id);
    }

    private void CloseModals()
    {
        IsEditExpenseModalOpen = false;
        IsEditSubscriptionModalOpen = false;
        IsRecordPaymentModalOpen = false;
        IsMemberFormModalOpen = false;
        IsDeleteMemberModalOpen = false;
        MemberPendingDeletion = null;
        ModalError = string.Empty;
    }

    private void HandleModalKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape")
        {
            CloseModals();
        }
    }

    private string FormatAmount(decimal amount) => $"{CurrencySymbol}{amount:N2}";

    private string FormatSignedAmount(decimal amount) =>
        amount > 0 ? $"+{CurrencySymbol}{amount:N2}" :
        amount < 0 ? $"-{CurrencySymbol}{Math.Abs(amount):N2}" :
        $"{CurrencySymbol}0.00";

    private static string GetNetClass(decimal net) =>
        net > 0.01m ? "net-positive" :
        net < -0.01m ? "net-negative" :
        "net-settled";
}