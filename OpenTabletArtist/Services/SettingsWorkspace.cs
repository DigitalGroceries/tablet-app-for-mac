using System;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletArtist.Domain;
using OtdInterop;

namespace OpenTabletArtist.Services;

/// <summary>The application's one editable document. Called on the host's UI thread; no UI dependency.</summary>
public sealed class SettingsWorkspace
{
    private readonly IOtdSettingsSession _session;
    private readonly bool _owned;
    private Settings? _draft;
    private Task<SettingsApplyOutcome> _pending = Task.FromResult(SettingsApplyOutcome.NoChange);
    private int _edit;
    private bool _failed;
    private bool _saving;

    // V28 #80 Option A: saving is automatic now, so an edit, a manual Save or a restore can arrive while a save is
    // running. They used to be refused ("changed elsewhere" / "paused") because a manual Save locked the page; now they
    // wait for the running save or restore to finish and then go ahead, so a save still never overlaps another write.
    private TaskCompletionSource? _busyDone;

    private void EnterBusy()
    {
        _saving = true;
        _busyDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void LeaveBusy()
    {
        _saving = false;
        _busyDone?.TrySetResult();
    }

    private async Task WaitWhileBusyAsync()
    {
        while (_saving && _busyDone is { } done) await done.Task;
    }

    /// <summary>Edits waiting for a running save or restore (counted as pending and unsaved, so nothing treats the
    /// document as settled while they wait).</summary>
    private int _held;

    /// <summary>A held edit is already the document (<see cref="Current"/>, the edit counter, <see cref="Generation"/>)
    /// from the moment it arrives, so whatever reads the settings meanwhile builds on it rather than reverting it; it
    /// reaches the driver once the save or restore is done (second review before release).</summary>
    private async Task<SettingsApplyOutcome> ApplyHeldAsync(Settings copy, int edit, int replaced)
    {
        try { await WaitWhileBusyAsync(); }
        finally { _held--; }
        if (IsPaused) return SettingsApplyOutcome.ChangedElsewhere;
        // Third review: a restore or reload ran while this edit waited. The document is the restored one now; sending
        // this older edit afterwards would undo the restore on the driver while the page shows the restored settings.
        if (replaced != _replaced) return SettingsApplyOutcome.NoChange with { Prepared = _session.GetCurrent() };
        return await (_pending = ApplyCoreAsync(copy, edit));
    }

    /// <summary>Counts restores and reloads (the document replaced from outside the edits).</summary>
    private int _replaced;

    // Digital Groceries 18 Dec 2026: Undo and Redo step through settings changes. A restore does not record itself.
    private readonly UndoHistory<HistoryStep> _history = new(30, long.MaxValue, _ => 1);

    /// <summary>One Undo step: the settings, and the screen boxes with them (19 Dec 2026; the boxes live in the app's own settings).</summary>
    private sealed record HistoryStep(Settings Settings, string Masks);

    private static HistoryStep Step(Settings s) => new(SettingsCodec.Clone(s), ScreenMasks.Raw());

    /// <summary>A screen box was edited by hand: one Undo step, the settings unchanged and the boxes as they were.</summary>
    public void RecordMaskEdit(string masksBefore)
    {
        if (_recordHistory && _draft is { } d) _history.Record(new HistoryStep(SettingsCodec.Clone(d), masksBefore));
    }
    private bool _recordHistory = true;

    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;

    public SettingsWorkspace(IOtdSettingsSession session, bool owned)
    {
        _session = session;
        _owned = owned;
        _draft = session.GetCurrent()?.Settings;
    }
    public Settings? Current => _draft is null ? null : SettingsCodec.Clone(_draft);
    public bool IsPaused => _session.IsPaused || _failed || _awaitingDecision;

    /// <summary>
    /// An adoption that could not finish because input arrived while it was running (#922).
    /// </summary>
    /// <remarks>
    /// The library has already taken the driver's values as its baseline by then, so the pre-apply
    /// comparison would let the artist's edit through against settings it was never weighed with. Held
    /// here instead, on the host's side of the decision, until an explicit Reload settles it — which is
    /// what every other pause means too.
    /// </remarks>
    private bool _awaitingDecision;
    public bool HasUnsavedChanges => _session.HasUnsavedChanges || !_pending.IsCompleted || _held > 0 || _failed;
    public bool HasPendingApply => !_pending.IsCompleted || _held > 0;

    /// <summary>
    /// Counts wholesale writes to the document: submitted applies, adoptions, restores (#922, #923).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A dialog that captures the whole settings and submits a profile from them minutes later has no
    /// way to notice that the ground moved underneath it — an adopted outside change, a Reload, a
    /// restore, a preset hotkey. Its submission then passes the pre-apply comparison, because the
    /// baseline it is weighed against is the new one, and quietly puts the old values back. Something
    /// that holds a document across time compares this instead.
    /// </para>
    /// <para>
    /// <b>Every apply counts, including the holder's own.</b> A preset switch, a tray remap and a
    /// monitor cycle all replace the document through the ordinary apply and are indistinguishable from
    /// it here (#923). Telling them apart is the holder's job, not this counter's: it knows which single
    /// step was its own and keeps up with that one only.
    /// </para>
    /// </remarks>
    public int Generation { get; private set; }

    public Task<SettingsApplyOutcome> ApplyAsync(Settings requested) => ApplyAsync(requested, record: true);

    private Task<SettingsApplyOutcome> ApplyAsync(Settings requested, bool record)
    {
        if (IsPaused) return Task.FromResult(SettingsApplyOutcome.ChangedElsewhere);
        var copy = SettingsCodec.Clone(requested);
        OtaSettingsPolicy.Prepare(copy, _owned);
        if (record && _recordHistory && _draft is { } before && !SettingsCodec.Same(before, copy))
            _history.Record(Step(before));
        _draft = copy;
        var edit = ++_edit;
        Generation++;
        if (_saving)
        {
            _held++;
            return ApplyHeldAsync(copy, edit, _replaced);
        }
        return _pending = ApplyCoreAsync(copy, edit);
    }

    public Task<SettingsApplyOutcome?> UndoAsync()
    {
        if (_draft is null || !_history.CanUndo) return Task.FromResult<SettingsApplyOutcome?>(null);
        var previous = _history.Undo(Step(_draft));
        return previous is null ? Task.FromResult<SettingsApplyOutcome?>(null) : RestoreHistoryAsync(previous);
    }

    public Task<SettingsApplyOutcome?> RedoAsync()
    {
        if (_draft is null || !_history.CanRedo) return Task.FromResult<SettingsApplyOutcome?>(null);
        var next = _history.Redo(Step(_draft));
        return next is null ? Task.FromResult<SettingsApplyOutcome?>(null) : RestoreHistoryAsync(next);
    }

    private async Task<SettingsApplyOutcome?> RestoreHistoryAsync(HistoryStep step)
    {
        ScreenMasks.SetRaw(step.Masks);
        var settings = step.Settings;
        var was = _recordHistory;
        _recordHistory = false;
        try { return await ApplyAsync(settings, record: false); }
        finally { _recordHistory = was; }
    }

    public Task<SettingsApplyOutcome> ApplyProfileAsync(Profile profile)
    {
        var settings = Current;
        if (settings is null) return Task.FromResult(SettingsApplyOutcome.Disconnected);
        var index = settings.Profiles.ToList().FindIndex(p => p.Tablet == profile.Tablet);
        if (index < 0) return Task.FromResult(SettingsApplyOutcome.Disconnected);
        settings.Profiles[index] = profile;
        return ApplyAsync(settings);
    }

    private async Task<SettingsApplyOutcome> ApplyCoreAsync(Settings requested, int edit)
    {
        var outcome = await _session.ApplyAsync(requested);
        if (edit == _edit)
        {
            _failed = !outcome.IsLive;
            if (outcome.Prepared is { } confirmed) _draft = confirmed.Settings;
        }
        return outcome;
    }

    public async Task<SettingsSaveOutcome> SaveAsync()
    {
        await WaitWhileBusyAsync();
        EnterBusy();
        try
        {
            await _pending;
            if (IsPaused) return new(SettingsSaveStatus.Paused);
            var outcome = await _session.SaveAsync();
            // An edit held during this save is newer than what was saved: keep it as the document.
            if (outcome.IsSaved && _held == 0) _draft = _session.GetCurrent()?.Settings;
            return outcome;
        }
        finally { LeaveBusy(); }
    }

    /// <summary>
    /// Observes the driver, and adopts what it finds when nothing local is at stake (#920).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The driver edits its own settings: attaching a tablet it has not seen makes it generate a profile
    /// and write the whole document back. Pausing for that stopped an artist who had done nothing but
    /// plug something in. While idle there is no draft to protect and nothing to merge — one live
    /// snapshot to show — so the honest response is to show what the driver actually holds.
    /// </para>
    /// <para>
    /// <b>Idle is not "saved".</b> Settings applied but not written to disk are live driver state; their
    /// difference from the file is not a reason to refuse a refresh. What makes this unsafe is a local
    /// edit that would be replaced: unsubmitted input, an apply in flight, a failed one awaiting a
    /// decision, or a pause somebody already has to answer.
    /// </para>
    /// <para>
    /// <b>Checked on both sides of the read.</b> Testing eligibility only before the observation is not
    /// enough: the read takes as long as the driver takes, and an edit can arrive — or start and finish —
    /// while it is outstanding. The edit counter is captured first and compared afterwards, so input that
    /// appeared during the observation keeps its pause instead of being adopted over.
    /// </para>
    /// <para>
    /// A pause that was already there is never cleared by this route. Answering it is the artist's, and
    /// a background poll silently resolving it is how a protection becomes a formality.
    /// </para>
    /// </remarks>
    /// <param name="editingIsIdle">
    /// Whether the host has unsubmitted editor input. Decided by OTA rather than the library: only the
    /// host knows what is half-typed into a control, and teaching the library about that is exactly the
    /// coupling this split removed.
    /// </param>
    public async Task<SettingsReloadOutcome> RefreshAsync(Func<bool> editingIsIdle)
    {
        // This workspace's pause, not the library's (#923). A pause raised here because input arrived
        // during an adoption is invisible to the library -- it has already taken the driver's values and
        // cleared its own -- so asking the library let a second outside change adopt straight over it.
        var pausedBefore = IsPaused;
        var editBefore = _edit;

        var observed = await _session.RefreshAsync();
        if (pausedBefore || observed.Status != SettingsReloadStatus.Paused) return observed;

        // Re-asked after the read, on the UI thread this runs on, so the answer describes now.
        if (!StillIdle(editBefore, editingIsIdle)) return observed;

        // Adoption is a SECOND read, and just as long. Asking once before it and publishing whatever
        // comes back discarded input that arrived while it was running — the check has to bracket the
        // whole sequence, not just its beginning (#922).
        //
        // The counter is claimed first, so anything the artist does during the read moves it past this
        // value and is visible afterwards. Adoption is its own edit as far as everything else is
        // concerned: it replaces what the editors are showing.
        var mine = ++_edit;
        var adopted = await AdoptAsync();
        if (adopted.Status != SettingsReloadStatus.Adopted) return adopted;

        if (StillIdle(mine, editingIsIdle)) return adopted;

        // Somebody started editing while this was adopting. Their input is theirs to keep, so it is not
        // published over — and the baseline underneath it has moved, so their next edit must not sail
        // through the pre-apply comparison as though nothing had. Paused until they decide.
        _awaitingDecision = true;
        return observed;
    }

    private bool StillIdle(int expectedEdit, Func<bool> editingIsIdle) =>
        expectedEdit == _edit && !HasPendingApply && !_failed && !_saving && editingIsIdle();

    public Task<SettingsReloadOutcome> ReloadAsync()
    {
        ++_edit;
        ++_replaced;
        return AdoptAsync();
    }

    /// <summary>Takes the driver's current document, without claiming the edit counter.</summary>
    /// <remarks>
    /// Split out because automatic adoption claims the counter itself, one step earlier, so that input
    /// arriving during the read is distinguishable afterwards. Reload claims it here instead.
    /// </remarks>
    private async Task<SettingsReloadOutcome> AdoptAsync()
    {
        var outcome = await _session.ReloadAsync();
        if (outcome.Adopted is { } adopted)
        {
            RememberReplacedDraft(adopted.Settings);
            _failed = false;
            _awaitingDecision = false;
            Generation++;
        }
        return outcome;
    }

    /// <summary>
    /// A reload or a revert replaced the document. Remember what it was, so Undo can step back.
    /// Digital Groceries 18 Dec 2026. An undo restore itself does not record.
    /// </summary>
    private void RememberReplacedDraft(Settings? next)
    {
        if (_recordHistory && _draft is { } before && next is not null && !SettingsCodec.Same(before, next))
            _history.Record(Step(before));
        _draft = next;
    }

    public async Task<SettingsRestoreOutcome> RestoreAsync()
    {
        await WaitWhileBusyAsync();
        if (IsPaused) return SettingsRestoreOutcome.Failed(null);
        EnterBusy();
        try
        {
            await _pending;
            if (IsPaused) return SettingsRestoreOutcome.Failed(null);
            var outcome = await _session.RestoreSavedAsync();
            if (!outcome.IsRestored)
            {
                _failed = outcome.Status != SettingsRestoreStatus.SourceUnavailable;
                return outcome;
            }
            ++_edit;
            ++_replaced;
            RememberReplacedDraft(outcome.Prepared?.Settings ?? _session.GetCurrent()?.Settings);
            _failed = false;
            Generation++;
            return SettingsRestoreOutcome.Restored;
        }
        finally { LeaveBusy(); }
    }
    public async Task<SettingsRestoreOutcome> RestoreFactoryAsync()
    {
        await WaitWhileBusyAsync();
        if (IsPaused) return SettingsRestoreOutcome.Failed(null);
        EnterBusy();
        try
        {
            await _pending;
            if (IsPaused) return SettingsRestoreOutcome.Failed(null);
            var outcome = await _session.RestoreFactoryAsync();
            if (!outcome.IsRestored)
            {
                _failed = true;
                return outcome;
            }
            ++_edit;
            ++_replaced;
            RememberReplacedDraft(outcome.Prepared?.Settings ?? _session.GetCurrent()?.Settings);
            _failed = false;
            Generation++;
            return SettingsRestoreOutcome.Restored;
        }
        finally { LeaveBusy(); }
    }
}

