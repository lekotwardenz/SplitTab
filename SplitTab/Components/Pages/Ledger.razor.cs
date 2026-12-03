using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using SplitTab.Models.Supabase;
using SplitTab.Services;

namespace SplitTab.Components.Pages;

public partial class Ledger
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private LedgerService LedgerService { get; set; } = default!;

    [Parameter]
    public string LedgerId { get; set; } = string.Empty;

    // Navigation & Copy Feedback State
    private string ActiveSection { get; set; } = "Ledger";
    private bool LinkCopied { get; set; }
    private string? CopiedHandleKey { get; set; }
    private bool IsSaving { get; set; }
    private string MemberUploadError { get; set; } = string.Empty;

    // Core Ledger Metadata
    private Guid CurrentLedgerDbId { get; set; }
    private string DisplayLedgerId { get; set; } = string.Empty;
    private string LedgerTitle { get; set; } = string.Empty;
    private string CurrencyCode { get; set; } = "PHP";
    private DateOnly LedgerCreatedDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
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
        public Dictionary<string, decimal> ParticipantShares { get; set; } = new(StringComparer.OrdinalIgnoreCase);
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
    private bool IsDeleteLedgerModalOpen { get; set; }
    private bool IsReceiptModalOpen { get; set; }
    private bool IsAnyModalOpen =>
        IsEditExpenseModalOpen ||
        IsEditSubscriptionModalOpen ||
        IsRecordPaymentModalOpen ||
        IsMemberFormModalOpen ||
        IsDeleteMemberModalOpen ||
        IsDeleteLedgerModalOpen ||
        IsReceiptModalOpen;
    private string ReceiptExportFormat { get; set; } = "PNG";
    private bool ReceiptCopied { get; set; }
    private bool IsDownloadingReceipt { get; set; }
    private DateTime ReceiptGeneratedAt { get; set; } = DateTime.Now;
    private string ModalError { get; set; } = string.Empty;

    // Member Add/Edit & Delete Modal State
    private bool IsAddingNewMember { get; set; }
    private Guid EditingMemberId { get; set; }
    private string MemberFormName { get; set; } = string.Empty;
    private List<EditableHandleItem> MemberFormHandles { get; set; } = new();
    private MemberProfileItem? MemberPendingDeletion { get; set; }

    // Add/Edit One-Off Expense Form Fields
    private bool IsAddingNewExpense { get; set; }
    private Guid EditingExpenseId { get; set; }
    private string EditExpenseDescription { get; set; } = string.Empty;
    private decimal EditExpenseTotalPaid { get; set; }
    private string EditExpensePaidBy { get; set; } = string.Empty;
    private DateOnly EditExpenseDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    private string EditExpenseNote { get; set; } = string.Empty;
    private string EditExpenseSplitMode { get; set; } = "Equal";
    private HashSet<string> EditExpenseParticipants { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, decimal> EditExpenseCustomShares { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Add/Edit Subscription Form Fields
    private bool IsAddingNewSub { get; set; }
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

    private decimal TotalSettledPayments => RecordedPayments.Sum(p => p.Amount);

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
                    if (string.Equals(exp.SplitMode, "Exact", StringComparison.OrdinalIgnoreCase) &&
                        exp.ParticipantShares.Count > 0)
                    {
                        foreach (var p in activeParticipants)
                        {
                            if (exp.ParticipantShares.TryGetValue(p, out var exactShare))
                            {
                                shareMap[p] += exactShare;
                            }
                        }
                    }
                    else if (string.Equals(exp.SplitMode, "%", StringComparison.OrdinalIgnoreCase) &&
                             exp.ParticipantShares.Count > 0)
                    {
                        var computedShares = ComputePercentageCurrencyShares(
                            exp.TotalPaid,
                            activeParticipants,
                            exp.ParticipantShares);
                        foreach (var kvp in computedShares)
                        {
                            shareMap[kvp.Key] += kvp.Value;
                        }
                    }
                    else
                    {
                        var splitShare = exp.TotalPaid / activeParticipants.Count;
                        foreach (var p in activeParticipants)
                        {
                            shareMap[p] += splitShare;
                        }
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

    protected override async Task OnParametersSetAsync()
    {
        await LoadWorkspaceAsync();
    }

    private async Task LoadWorkspaceAsync()
    {
        var workspace = await LedgerService.GetWorkspaceByCodeAsync(LedgerId);
        if (workspace is null)
        {
            Navigation.NavigateTo("/", replace: true);
            return;
        }

        CurrentLedgerDbId = workspace.Ledger.Id;
        DisplayLedgerId = workspace.Ledger.Code;
        LedgerTitle = workspace.Ledger.Title;
        CurrencyCode = workspace.Ledger.CurrencyCode;
        LedgerCreatedDate = DateOnly.FromDateTime(workspace.Ledger.CreatedAt.ToLocalTime());

        Members.Clear();
        MemberProfiles.Clear();
        MemberHandles.Clear();
        RecordedPayments.Clear();

        var memberNameById = new Dictionary<Guid, string>();
        foreach (var member in workspace.Members)
        {
            Members.Add(member.Name);
            memberNameById[member.Id] = member.Name;
            MemberProfiles.Add(new MemberProfileItem
            {
                Id = member.Id,
                Name = member.Name,
                DateJoined = member.JoinedAt,
                AvatarDataUrl = member.AvatarUrl
            });

            MemberHandles[member.Name] = workspace.Handles
                .Where(h => h.MemberId == member.Id)
                .Select(h => new PaymentHandle(h.PlatformLabel, h.HandleValue))
                .ToList();
        }

        Expenses = workspace.Expenses.Select(e => new OneOffExpenseItem
        {
            Id = e.Id,
            Description = e.Description,
            TotalPaid = e.TotalPaid,
            PaidBy = memberNameById.GetValueOrDefault(e.PaidByMemberId, string.Empty),
            Date = e.ExpenseDate,
            Note = e.Note,
            SplitMode = e.SplitMode,
            Participants = e.ParticipantMemberIds
                .Where(memberNameById.ContainsKey)
                .Select(id => memberNameById[id])
                .ToList(),
            ParticipantShares = e.ParticipantShares
                .Where(kvp => memberNameById.ContainsKey(kvp.Key))
                .ToDictionary(
                    kvp => memberNameById[kvp.Key],
                    kvp => kvp.Value,
                    StringComparer.OrdinalIgnoreCase)
        }).ToList();

        Subscriptions = workspace.Subscriptions.Select(s => new RecurringSubscriptionItem
        {
            Id = s.Id,
            ServiceName = s.ServiceName,
            PerCycleAmount = s.PerCycleAmount,
            PaidBy = memberNameById.GetValueOrDefault(s.PaidByMemberId, string.Empty),
            BillingCadence = s.BillingCadence,
            DateStarted = s.DateStarted,
            CyclesElapsed = s.CyclesElapsed,
            IsPaused = s.IsPaused,
            Participants = s.ParticipantMemberIds
                .Where(memberNameById.ContainsKey)
                .Select(id => memberNameById[id])
                .ToList()
        }).ToList();

        foreach (var payment in workspace.RecordedPayments)
        {
            RecordedPayments.Add(new RecordedPayment(
                payment.Id,
                memberNameById.GetValueOrDefault(payment.FromMemberId, string.Empty),
                memberNameById.GetValueOrDefault(payment.ToMemberId, string.Empty),
                payment.Amount,
                payment.PaidAt.ToLocalTime()));
        }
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
            var copied = await JS.InvokeAsync<bool>("splitTabLedger.copyText", Navigation.Uri);
            if (copied)
            {
                LinkCopied = true;
                StateHasChanged();
                await Task.Delay(2000);
                LinkCopied = false;
            }
        }
        catch (JSException)
        {
            LinkCopied = false;
        }
    }

    private async Task CopyHandleAsync(string key, string value)
    {
        try
        {
            var copied = await JS.InvokeAsync<bool>("splitTabLedger.copyText", value);
            if (copied)
            {
                CopiedHandleKey = key;
                StateHasChanged();
                await Task.Delay(1800);
                if (CopiedHandleKey == key)
                {
                    CopiedHandleKey = null;
                }
            }
        }
        catch (JSException)
        {
            CopiedHandleKey = null;
        }
    }

    private Guid? FindMemberId(string memberName) =>
        MemberProfiles.FirstOrDefault(p => string.Equals(p.Name, memberName, StringComparison.OrdinalIgnoreCase))?.Id;

    private async Task MarkTransferPaid(TransferSuggestion transfer)
    {
        if (IsSaving) return;

        var fromId = FindMemberId(transfer.FromMember);
        var toId = FindMemberId(transfer.ToMember);
        if (fromId is null || toId is null) return;

        IsSaving = true;
        try
        {
            var created = await LedgerService.RecordPaymentAsync(new RecordedPaymentRecord
            {
                Id = Guid.NewGuid(),
                LedgerId = CurrentLedgerDbId,
                FromMemberId = fromId.Value,
                ToMemberId = toId.Value,
                Amount = transfer.Amount,
                PaidAt = DateTime.UtcNow
            });

            RecordedPayments.Add(new RecordedPayment(
                created.Id,
                transfer.FromMember,
                transfer.ToMember,
                created.Amount,
                created.PaidAt.ToLocalTime()));
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task RemoveRecordedPayment(Guid id)
    {
        if (IsSaving) return;
        IsSaving = true;
        try
        {
            await LedgerService.DeleteRecordedPaymentAsync(id);
            RecordedPayments.RemoveAll(p => p.Id == id);
        }
        finally
        {
            IsSaving = false;
        }
    }

    // =========================================
    // MEMBERS DIRECTORY ACTIONS (AVATAR, ADD, EDIT, DELETE)
    // =========================================
    private async Task HandleAvatarUploadAsync(MemberProfileItem profile, InputFileChangeEventArgs e)
    {
        var file = e.File;
        if (file is null || CurrentLedgerDbId == Guid.Empty) return;

        MemberUploadError = string.Empty;
        try
        {
            var publicUrl = await LedgerService.UploadMemberAvatarAsync(CurrentLedgerDbId, profile.Id, file);
            profile.AvatarDataUrl = publicUrl;
        }
        catch (Exception ex)
        {
            MemberUploadError = $"Failed to upload photo for {profile.Name}: {ex.Message}";
        }
        finally
        {
            await InvokeAsync(StateHasChanged);
        }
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

    private async Task SaveMemberForm()
    {
        if (IsSaving) return;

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

        IsSaving = true;
        try
        {
            if (IsAddingNewMember)
            {
                if (Members.Any(m => string.Equals(m, trimmedName, StringComparison.OrdinalIgnoreCase)))
                {
                    ModalError = "A member with that name already exists.";
                    return;
                }

                var (createdMember, createdHandles) = await LedgerService.AddMemberAsync(
                    CurrentLedgerDbId,
                    trimmedName,
                    cleanedHandles.Select(h => (h.Label, h.Value)));

                Members.Add(createdMember.Name);
                MemberProfiles.Add(new MemberProfileItem
                {
                    Id = createdMember.Id,
                    Name = createdMember.Name,
                    DateJoined = createdMember.JoinedAt,
                    AvatarDataUrl = createdMember.AvatarUrl
                });
                MemberHandles[createdMember.Name] = createdHandles
                    .Select(h => new PaymentHandle(h.PlatformLabel, h.HandleValue))
                    .ToList();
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

                var updatedHandles = await LedgerService.UpdateMemberAsync(
                    new LedgerMemberRecord
                    {
                        Id = profile.Id,
                        LedgerId = CurrentLedgerDbId,
                        Name = trimmedName,
                        AvatarUrl = profile.AvatarDataUrl,
                        JoinedAt = profile.DateJoined
                    },
                    cleanedHandles.Select(h => (h.Label, h.Value)));

                // Rename across Members list, expenses, subscriptions, recorded payments, and handles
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

                for (int i = 0; i < RecordedPayments.Count; i++)
                {
                    var p = RecordedPayments[i];
                    var newFrom = string.Equals(p.FromMember, oldName, StringComparison.OrdinalIgnoreCase) ? trimmedName : p.FromMember;
                    var newTo = string.Equals(p.ToMember, oldName, StringComparison.OrdinalIgnoreCase) ? trimmedName : p.ToMember;
                    if (!string.Equals(newFrom, p.FromMember, StringComparison.Ordinal) ||
                        !string.Equals(newTo, p.ToMember, StringComparison.Ordinal))
                    {
                        RecordedPayments[i] = p with { FromMember = newFrom, ToMember = newTo };
                    }
                }

                if (!string.Equals(oldName, trimmedName, StringComparison.OrdinalIgnoreCase))
                {
                    MemberHandles.Remove(oldName);
                }

                profile.Name = trimmedName;
                MemberHandles[trimmedName] = updatedHandles
                    .Select(h => new PaymentHandle(h.PlatformLabel, h.HandleValue))
                    .ToList();
            }

            CloseModals();
        }
        catch (Exception)
        {
            ModalError = "Unable to save member changes. Please try again.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void OpenDeleteMemberModal(MemberProfileItem profile)
    {
        ModalError = string.Empty;
        MemberPendingDeletion = profile;
        IsDeleteMemberModalOpen = true;
    }

    private async Task ConfirmDeleteMember()
    {
        if (IsSaving) return;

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

        if (MemberPendingDeletion.Id == Guid.Empty)
        {
            ModalError = "Unable to identify this member. Refresh the page and try again.";
            return;
        }

        var targetName = MemberPendingDeletion.Name;
        var hasExpenseOrSubPaid = !string.IsNullOrWhiteSpace(targetName) && (
            Expenses.Any(e => string.Equals(e.PaidBy, targetName, StringComparison.OrdinalIgnoreCase)) ||
            Subscriptions.Any(s => string.Equals(s.PaidBy, targetName, StringComparison.OrdinalIgnoreCase)));

        if (hasExpenseOrSubPaid)
        {
            ModalError = $"Cannot remove {targetName} because they are listed as the payer on existing expenses or subscriptions. Reassign or delete those records first.";
            return;
        }

        IsSaving = true;
        try
        {
            await LedgerService.DeleteMemberAsync(CurrentLedgerDbId, MemberPendingDeletion.Id);
            await LoadWorkspaceAsync();
            CloseModals();
        }
        catch (InvalidOperationException ex)
        {
            ModalError = ex.Message;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SplitTab] ConfirmDeleteMember failed: {ex}");
            ModalError = $"Unable to remove member: {FormatExceptionMessage(ex)}";
        }
        finally
        {
            IsSaving = false;
        }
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

    private async Task SaveRecordedPayment()
    {
        if (IsSaving) return;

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

        var fromId = FindMemberId(PaymentFromMember);
        var toId = FindMemberId(PaymentToMember);
        if (fromId is null || toId is null)
        {
            ModalError = "Select valid payer and recipient members.";
            return;
        }

        IsSaving = true;
        try
        {
            var amount = Math.Round(PaymentAmount, 2);
            var created = await LedgerService.RecordPaymentAsync(new RecordedPaymentRecord
            {
                Id = Guid.NewGuid(),
                LedgerId = CurrentLedgerDbId,
                FromMemberId = fromId.Value,
                ToMemberId = toId.Value,
                Amount = amount,
                PaidAt = DateTime.UtcNow
            });

            RecordedPayments.Add(new RecordedPayment(
                created.Id,
                PaymentFromMember,
                PaymentToMember,
                created.Amount,
                created.PaidAt.ToLocalTime()));
            CloseModals();
        }
        catch (Exception)
        {
            ModalError = "Unable to record payment. Please try again.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    // Add/Edit One-Off Expense Modal
    private decimal ActivePercentageSum =>
        EditExpenseParticipants.Sum(m => EditExpenseCustomShares.GetValueOrDefault(m, 0m));

    private decimal ActiveExactSum =>
        EditExpenseParticipants.Sum(m => EditExpenseCustomShares.GetValueOrDefault(m, 0m));

    private void InitializeEditExpenseCustomShares(IReadOnlyDictionary<string, decimal>? existingShares = null)
    {
        EditExpenseCustomShares = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var member in Members)
        {
            var value = existingShares is not null && existingShares.TryGetValue(member, out var saved)
                ? saved
                : 0m;
            EditExpenseCustomShares[member] = value;
        }
    }

    private void OpenAddExpenseModal()
    {
        ModalError = string.Empty;
        IsAddingNewExpense = true;
        EditingExpenseId = Guid.Empty;
        EditExpenseDescription = string.Empty;
        EditExpenseTotalPaid = 0m;
        EditExpensePaidBy = Members.FirstOrDefault() ?? string.Empty;
        EditExpenseDate = DateOnly.FromDateTime(DateTime.Today);
        EditExpenseNote = string.Empty;
        EditExpenseSplitMode = "Equal";
        EditExpenseParticipants = new HashSet<string>(Members, StringComparer.OrdinalIgnoreCase);
        InitializeEditExpenseCustomShares();
        IsEditExpenseModalOpen = true;
    }

    private void OpenEditExpenseModal(OneOffExpenseItem item)
    {
        ModalError = string.Empty;
        IsAddingNewExpense = false;
        EditingExpenseId = item.Id;
        EditExpenseDescription = item.Description;
        EditExpenseTotalPaid = item.TotalPaid;
        EditExpensePaidBy = item.PaidBy;
        EditExpenseDate = item.Date;
        EditExpenseNote = item.Note;
        EditExpenseSplitMode = item.SplitMode;
        EditExpenseParticipants = new HashSet<string>(item.Participants, StringComparer.OrdinalIgnoreCase);
        InitializeEditExpenseCustomShares(item.ParticipantShares);
        if (string.Equals(EditExpenseSplitMode, "Exact", StringComparison.OrdinalIgnoreCase))
        {
            EditExpenseTotalPaid = Math.Round(ActiveExactSum, 2);
        }
        IsEditExpenseModalOpen = true;
    }

    private void OnExpenseSplitModeChanged(ChangeEventArgs e)
    {
        EditExpenseSplitMode = e.Value?.ToString() ?? "Equal";
        ModalError = string.Empty;
        if (string.Equals(EditExpenseSplitMode, "Exact", StringComparison.OrdinalIgnoreCase))
        {
            EditExpenseTotalPaid = Math.Round(ActiveExactSum, 2);
        }
    }

    private decimal GetExpenseCustomShareValue(string member) =>
        EditExpenseCustomShares.GetValueOrDefault(member, 0m);

    private void OnExpenseCustomShareChanged(string member, ChangeEventArgs e)
    {
        var parsed = decimal.TryParse(e.Value?.ToString(), out var val) ? Math.Max(0m, val) : 0m;
        if (string.Equals(EditExpenseSplitMode, "%", StringComparison.OrdinalIgnoreCase))
        {
            parsed = Math.Min(100m, parsed);
        }

        EditExpenseCustomShares[member] = Math.Round(parsed, 2);

        if (string.Equals(EditExpenseSplitMode, "Exact", StringComparison.OrdinalIgnoreCase))
        {
            EditExpenseTotalPaid = Math.Round(ActiveExactSum, 2);
        }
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
            EditExpenseCustomShares[member] = 0m;
        }

        if (string.Equals(EditExpenseSplitMode, "Exact", StringComparison.OrdinalIgnoreCase))
        {
            EditExpenseTotalPaid = Math.Round(ActiveExactSum, 2);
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

    private static Dictionary<string, decimal> ComputePercentageCurrencyShares(
        decimal totalPaid,
        IReadOnlyList<string> activeParticipants,
        IReadOnlyDictionary<string, decimal> percentages)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (activeParticipants.Count == 0) return result;

        decimal runningSum = 0m;
        for (int i = 0; i < activeParticipants.Count; i++)
        {
            var member = activeParticipants[i];
            if (i < activeParticipants.Count - 1)
            {
                var pct = percentages.GetValueOrDefault(member, 0m);
                var share = Math.Round(totalPaid * (pct / 100m), 2);
                result[member] = share;
                runningSum += share;
            }
            else
            {
                result[member] = Math.Round(totalPaid - runningSum, 2);
            }
        }

        return result;
    }

    private async Task SaveExpenseEdit()
    {
        if (IsSaving) return;

        if (string.IsNullOrWhiteSpace(EditExpenseDescription))
        {
            ModalError = "Description is required.";
            return;
        }

        if (EditExpenseParticipants.Count == 0)
        {
            ModalError = "Select at least one member involved in this expense.";
            return;
        }

        if (string.Equals(EditExpenseSplitMode, "Exact", StringComparison.OrdinalIgnoreCase))
        {
            EditExpenseTotalPaid = Math.Round(ActiveExactSum, 2);
        }

        if (EditExpenseTotalPaid <= 0)
        {
            ModalError = "Total paid must be greater than zero.";
            return;
        }

        if (string.Equals(EditExpenseSplitMode, "%", StringComparison.OrdinalIgnoreCase) &&
            Math.Abs(ActivePercentageSum - 100m) > 0.01m)
        {
            ModalError = $"Percentages for selected participants must total 100% (currently {ActivePercentageSum:0.##}%).";
            return;
        }

        var paidById = FindMemberId(EditExpensePaidBy);
        if (paidById is null)
        {
            ModalError = "Select a valid member who paid.";
            return;
        }

        var participantNames = Members.Where(m => EditExpenseParticipants.Contains(m)).ToList();
        var participantIds = participantNames
            .Select(FindMemberId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        var customSharesById = new Dictionary<Guid, decimal>();
        var customSharesByName = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        if (!string.Equals(EditExpenseSplitMode, "Equal", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var name in participantNames)
            {
                var id = FindMemberId(name);
                if (id.HasValue)
                {
                    var shareVal = Math.Round(EditExpenseCustomShares.GetValueOrDefault(name, 0m), 2);
                    customSharesById[id.Value] = shareVal;
                    customSharesByName[name] = shareVal;
                }
            }
        }

        IsSaving = true;
        try
        {
            var record = new OneOffExpenseRecord
            {
                Id = IsAddingNewExpense ? Guid.NewGuid() : EditingExpenseId,
                LedgerId = CurrentLedgerDbId,
                PaidByMemberId = paidById.Value,
                Description = EditExpenseDescription.Trim(),
                TotalPaid = Math.Round(EditExpenseTotalPaid, 2),
                ExpenseDate = EditExpenseDate,
                Note = EditExpenseNote.Trim(),
                SplitMode = EditExpenseSplitMode,
                ParticipantMemberIds = participantIds,
                ParticipantShares = customSharesById
            };

            if (IsAddingNewExpense)
            {
                await LedgerService.AddExpenseAsync(record);
                await LoadWorkspaceAsync();
            }
            else
            {
                await LedgerService.UpdateExpenseAsync(record);

                var target = Expenses.FirstOrDefault(e => e.Id == EditingExpenseId);
                if (target is not null)
                {
                    target.Description = record.Description;
                    target.TotalPaid = record.TotalPaid;
                    target.PaidBy = EditExpensePaidBy;
                    target.Date = record.ExpenseDate;
                    target.Note = record.Note;
                    target.SplitMode = record.SplitMode;
                    target.Participants = participantNames;
                    target.ParticipantShares = customSharesByName;
                }
            }

            CloseModals();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SplitTab] SaveExpenseEdit failed: {ex}");
            ModalError = $"Unable to save expense: {FormatExceptionMessage(ex)}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task RemoveExpense(Guid id)
    {
        if (IsSaving) return;
        IsSaving = true;
        try
        {
            await LedgerService.DeleteExpenseAsync(id);
            Expenses.RemoveAll(e => e.Id == id);
        }
        finally
        {
            IsSaving = false;
        }
    }

    // Add/Edit Recurring Subscription Modal
    private void OpenAddSubscriptionModal()
    {
        ModalError = string.Empty;
        IsAddingNewSub = true;
        EditingSubId = Guid.Empty;
        EditSubServiceName = string.Empty;
        EditSubPerCycleAmount = 0m;
        EditSubPaidBy = Members.FirstOrDefault() ?? string.Empty;
        EditSubCadence = "Month";
        EditSubDateStarted = DateOnly.FromDateTime(DateTime.Today);
        EditSubParticipants = new HashSet<string>(Members, StringComparer.OrdinalIgnoreCase);
        IsEditSubscriptionModalOpen = true;
    }

    private void OpenEditSubscriptionModal(RecurringSubscriptionItem sub)
    {
        ModalError = string.Empty;
        IsAddingNewSub = false;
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

    private async Task SaveSubscriptionEdit()
    {
        if (IsSaving) return;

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

        var paidById = FindMemberId(EditSubPaidBy);
        if (paidById is null)
        {
            ModalError = "Select a valid member who paid.";
            return;
        }

        var participantNames = Members.Where(m => EditSubParticipants.Contains(m)).ToList();
        var participantIds = participantNames
            .Select(FindMemberId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        RecurringSubscriptionItem? target = null;
        if (!IsAddingNewSub)
        {
            target = Subscriptions.FirstOrDefault(s => s.Id == EditingSubId);
            if (target is null)
            {
                CloseModals();
                return;
            }
        }

        if (CurrentLedgerDbId == Guid.Empty)
        {
            ModalError = "Workspace ledger ID is not loaded.";
            return;
        }

        IsSaving = true;
        try
        {
            var record = new RecurringSubscriptionRecord
            {
                Id = IsAddingNewSub ? Guid.NewGuid() : EditingSubId,
                LedgerId = CurrentLedgerDbId,
                PaidByMemberId = paidById.Value,
                ServiceName = EditSubServiceName.Trim(),
                PerCycleAmount = Math.Round(EditSubPerCycleAmount, 2),
                BillingCadence = EditSubCadence,
                DateStarted = EditSubDateStarted,
                CyclesElapsed = Math.Max(1, target?.CyclesElapsed ?? 1),
                IsPaused = target?.IsPaused ?? false,
                ParticipantMemberIds = participantIds
            };

            if (IsAddingNewSub)
            {
                await LedgerService.AddSubscriptionAsync(record);
                await LoadWorkspaceAsync();
            }
            else if (target is not null)
            {
                await LedgerService.UpdateSubscriptionAsync(record);

                target.ServiceName = record.ServiceName;
                target.PerCycleAmount = record.PerCycleAmount;
                target.PaidBy = EditSubPaidBy;
                target.BillingCadence = record.BillingCadence;
                target.DateStarted = record.DateStarted;
                target.Participants = participantNames;
            }

            CloseModals();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SplitTab] SaveSubscriptionEdit failed: {ex}");
            ModalError = $"Unable to save subscription: {FormatExceptionMessage(ex)}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task ToggleSubscriptionPause(RecurringSubscriptionItem sub)
    {
        if (IsSaving) return;
        IsSaving = true;
        try
        {
            var nextPaused = !sub.IsPaused;
            await LedgerService.ToggleSubscriptionPauseAsync(sub.Id, nextPaused);
            sub.IsPaused = nextPaused;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task RemoveSubscription(Guid id)
    {
        if (IsSaving) return;
        IsSaving = true;
        try
        {
            await LedgerService.DeleteSubscriptionAsync(id);
            Subscriptions.RemoveAll(s => s.Id == id);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void OpenDeleteLedgerModal()
    {
        ModalError = string.Empty;
        IsDeleteLedgerModalOpen = true;
    }

    private async Task ConfirmDeleteLedger()
    {
        if (IsSaving || CurrentLedgerDbId == Guid.Empty) return;

        IsSaving = true;
        try
        {
            await LedgerService.DeleteLedgerAsync(CurrentLedgerDbId);
            CloseModals();
            Navigation.NavigateTo("/");
        }
        catch (Exception)
        {
            ModalError = "Unable to delete ledger. Please try again.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void OpenReceiptModal()
    {
        ModalError = string.Empty;
        ReceiptCopied = false;
        ReceiptGeneratedAt = DateTime.Now;
        IsReceiptModalOpen = true;
    }

    private void SetReceiptFormat(string format)
    {
        ReceiptExportFormat = format;
    }

    private string GetSanitizedReceiptBaseFilename()
    {
        var raw = string.IsNullOrWhiteSpace(LedgerTitle) ? "splittab" : LedgerTitle.Trim().ToLowerInvariant();
        var chars = raw.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var collapsed = string.Join("-", new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(collapsed) ? "splittab-receipt" : $"{collapsed}-receipt";
    }

    private string BuildReceiptPlainText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("SPLITTAB RECEIPT");
        sb.AppendLine(LedgerTitle);
        sb.AppendLine($"Currency: {CurrencyCode} ({CurrencySymbol})");
        sb.AppendLine($"Generated: {ReceiptGeneratedAt:MMM dd, yyyy hh:mm tt}");
        sb.AppendLine(new string('-', 42));
        sb.AppendLine($"Total Group Spend: {FormatAmount(TotalGroupSpend)}");
        sb.AppendLine($"One-Off Bills: {FormatAmount(TotalOneOffBills)}");
        sb.AppendLine($"Accrued Subscriptions: {FormatAmount(TotalAccruedSubscriptions)}");
        sb.AppendLine($"Settled Payments: {FormatAmount(TotalSettledPayments)}");
        sb.AppendLine();

        sb.AppendLine("ONE-OFF EXPENSES:");
        if (Expenses.Count == 0)
        {
            sb.AppendLine("  (None)");
        }
        else
        {
            foreach (var exp in Expenses)
            {
                sb.AppendLine($"  - {exp.Description} | Paid by {exp.PaidBy} | {exp.SplitMode} | {FormatAmount(exp.TotalPaid)}");
            }
        }
        sb.AppendLine();

        sb.AppendLine("RECURRING SUBSCRIPTIONS:");
        if (Subscriptions.Count == 0)
        {
            sb.AppendLine("  (None)");
        }
        else
        {
            foreach (var sub in Subscriptions)
            {
                var accrued = sub.PerCycleAmount * Math.Max(1, sub.CyclesElapsed);
                sb.AppendLine($"  - {sub.ServiceName} | {sub.BillingCadence} ({sub.CyclesElapsed} cycle(s)) | Paid by {sub.PaidBy} | {FormatAmount(accrued)}");
            }
        }
        sb.AppendLine();

        sb.AppendLine("MEMBER NET BALANCES:");
        foreach (var row in ComputedMemberBalances)
        {
            sb.AppendLine($"  - {row.Member}: Paid {FormatAmount(row.Paid)}, Share {FormatAmount(row.Share)}, Net {FormatSignedAmount(row.Net)}");
        }
        sb.AppendLine();

        sb.AppendLine("SUGGESTED TRANSFERS:");
        if (SuggestedTransfers.Count == 0)
        {
            sb.AppendLine("  All settled up!");
        }
        else
        {
            foreach (var t in SuggestedTransfers)
            {
                sb.AppendLine($"  - {t.FromMember} -> {t.ToMember}: {FormatAmount(t.Amount)}");
            }
        }

        return sb.ToString();
    }

    private async Task CopyReceiptTextAsync()
    {
        try
        {
            var copied = await JS.InvokeAsync<bool>("splitTabLedger.copyText", BuildReceiptPlainText());
            if (copied)
            {
                ReceiptCopied = true;
                StateHasChanged();
                await Task.Delay(2000);
                ReceiptCopied = false;
            }
        }
        catch (JSException)
        {
            ModalError = "Unable to copy receipt text to clipboard.";
        }
    }

    private async Task DownloadReceiptAsync()
    {
        if (IsDownloadingReceipt) return;
        IsDownloadingReceipt = true;
        ModalError = string.Empty;
        try
        {
            var payload = new
            {
                title = LedgerTitle,
                currency = $"{CurrencyCode} ({CurrencySymbol})",
                generatedAt = ReceiptGeneratedAt.ToString("MMM dd, yyyy hh:mm tt"),
                totalGroupSpend = FormatAmount(TotalGroupSpend),
                totalOneOffBills = FormatAmount(TotalOneOffBills),
                totalAccruedSubscriptions = FormatAmount(TotalAccruedSubscriptions),
                totalSettledPayments = FormatAmount(TotalSettledPayments),
                expenses = Expenses.Select(e => new
                {
                    description = e.Description,
                    paidBy = e.PaidBy,
                    splitMode = e.SplitMode,
                    amount = FormatAmount(e.TotalPaid)
                }).ToList(),
                subscriptions = Subscriptions.Select(s => new
                {
                    serviceName = s.ServiceName,
                    cadence = s.BillingCadence,
                    cyclesElapsed = Math.Max(1, s.CyclesElapsed),
                    paidBy = s.PaidBy,
                    accruedAmount = FormatAmount(s.PerCycleAmount * Math.Max(1, s.CyclesElapsed))
                }).ToList(),
                balances = ComputedMemberBalances.Select(b => new
                {
                    member = b.Member,
                    paid = FormatAmount(b.Paid),
                    share = FormatAmount(b.Share),
                    net = FormatSignedAmount(b.Net)
                }).ToList(),
                transfers = SuggestedTransfers.Select(t => new
                {
                    fromMember = t.FromMember,
                    toMember = t.ToMember,
                    amount = FormatAmount(t.Amount)
                }).ToList()
            };

            var filename = GetSanitizedReceiptBaseFilename();
            var fn = string.Equals(ReceiptExportFormat, "PDF", StringComparison.OrdinalIgnoreCase)
                ? "splitTabLedger.downloadReceiptPdf"
                : "splitTabLedger.downloadReceiptPng";

            await JS.InvokeVoidAsync(fn, payload, filename);
        }
        catch (JSException ex)
        {
            ModalError = $"Unable to export receipt: {ex.Message}";
        }
        finally
        {
            IsDownloadingReceipt = false;
        }
    }

    private void CloseModals()
    {
        IsEditExpenseModalOpen = false;
        IsEditSubscriptionModalOpen = false;
        IsRecordPaymentModalOpen = false;
        IsMemberFormModalOpen = false;
        IsDeleteMemberModalOpen = false;
        IsDeleteLedgerModalOpen = false;
        IsReceiptModalOpen = false;
        ReceiptCopied = false;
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

    private static string FormatExceptionMessage(Exception ex) =>
        ex.InnerException is not null
            ? $"{ex.Message} ({ex.InnerException.Message})"
            : ex.Message;

    private static string GetNetClass(decimal net) =>
        net > 0.01m ? "net-positive" :
        net < -0.01m ? "net-negative" :
        "net-settled";
}