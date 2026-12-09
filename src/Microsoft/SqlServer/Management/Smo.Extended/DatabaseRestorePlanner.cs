// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.SmoExtended;

namespace Microsoft.SqlServer.Management.Smo
{
    /// <summary>
    /// Create restore plan status event args
    /// </summary>
    public class CreateRestorePlanEventArgs
    {
        /// <summary>
        /// status
        /// </summary>
        public string Status;
        /// <summary>
        /// Initializes a new instance of the <see cref="CreateRestorePlanEventArgs"/> class.
        /// </summary>
        /// <param name="status">status</param>
        public CreateRestorePlanEventArgs(string status)
        {
            this.Status = status;
        }
    }

    /// <summary>
    /// Database Restore Planner.
    /// </summary>
    public sealed class DatabaseRestorePlanner
    {
#region constructor

        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseRestorePlanner"/> class.
        /// </summary>
        /// <param name="server">The server.</param>
        public DatabaseRestorePlanner(Server server)
        {
            if (null == server)
            {
                throw new ArgumentNullException("Server");
            }
            this.Server = server;
            this.RestoreToLastBackup = true;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseRestorePlanner"/> class.
        /// </summary>
        /// <param name="server">The server.</param>
        /// <param name="databaseName">Name of the database.</param>
        public DatabaseRestorePlanner(Server server, String databaseName)
            : this(server)
        {
            if (null == databaseName)
            {
                throw new ArgumentNullException("DatabaseName");
            }
            this.DatabaseName = databaseName;
            this.RestoreToLastBackup = true;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseRestorePlanner"/> class.
        /// For point in time recovery.
        /// </summary>
        /// <param name="server">The server.</param>
        /// <param name="databaseName">Name of the database.</param>
        /// <param name="pointInTime">The point in time to restore.</param>
        /// <param name="tailLogBackupFile">The tail log backup device item.</param>
        public DatabaseRestorePlanner(Server server, String databaseName, DateTime pointInTime, string tailLogBackupFile)
            : this(server, databaseName)
        {
            this.RestoreToLastBackup = false;
            this.RestoreToPointInTime = pointInTime;
            this.TailLogBackupFile = tailLogBackupFile;
        }
#endregion

#region properties

        private Server server;
        /// <summary>
        /// Gets or sets the server.
        /// </summary>
        /// <value>The server.</value>
        public Server Server
        {
            get
            {
                return server;
            }
            set
            {
                if (this.server != value)
                {
                    this.server = value;
                    this.backupSets = null;
                }
            }
        }

        private string databaseName;
        /// <summary>
        /// Gets or sets the name of the database.
        /// </summary>
        /// <value>The name of the database.</value>
        public String DatabaseName
        {
            get
            {
                return databaseName;
            }
            set
            {
                if (value == null || !value.Equals(this.databaseName))
                {
                    this.databaseName = value;
                    this.backupSets = null;
                }
            }
        }

        /// <summary>
        /// Whether to include snapshot backups in the enumeration.
        /// Must be set before retrieving BackupSets property.
        /// </summary>
        public bool IncludeSnapshotBackups = false;

        /// <summary>
        /// Gets or sets a value indicating whether [restore to last backup].
        /// </summary>
        /// <value>
        /// 	<c>true</c> if [restore to last backup]; otherwise, <c>false</c>.
        /// </value>
        public bool RestoreToLastBackup
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the restore to point in time.
        /// </summary>
        /// <value>The restore to point in time.</value>
        public DateTime RestoreToPointInTime
        {
            get;
            set;
        }

        private bool readHeaderFromMedia;
        /// <summary>
        /// Gets or sets a value indicating whether [read header from devices].
        /// </summary>
        /// <value>
        /// 	<c>true</c> if [read header from devices]; otherwise, <c>false</c>.
        /// </value>
        public bool ReadHeaderFromMedia
        {
            get
            {
                return readHeaderFromMedia;
            }
            set
            {
                if (this.readHeaderFromMedia != value)
                {
                    this.readHeaderFromMedia = value;
                    this.backupSets = null;
                }
            }
        }

        private BackupDeviceCollection backupMediaList = new BackupDeviceCollection();
        /// <summary>
        /// Gets the backup device item list.
        /// </summary>
        /// <value>The backup device item list.</value>
        public ICollection<BackupDeviceItem> BackupMediaList
        {
            get { return backupMediaList; }
        }


        /// <summary>
        /// Gets or sets a value indicating whether to [backup tail log].
        /// </summary>
        /// <value><c>true</c> if [backup tail log]; otherwise, <c>false</c>.</value>
        public bool BackupTailLog
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets a value indicating whether to backup tail log with NoRecovery.
        /// </summary>
        /// <value><c>true</c> if NoRecovery is set; otherwise, <c>false</c>.</value>
        public bool TailLogWithNoRecovery
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the tail log backup file.
        /// </summary>
        /// <value>New tail log backup file.</value>
        public string TailLogBackupFile
        {
            get;
            set;
        }

        /// <summary>
        /// Create restore plan status update delegate
        /// </summary>
        public delegate void CreateRestorePlanEventHandler(object sender, CreateRestorePlanEventArgs e);

        /// <summary>
        /// Create restore plan status update event handler
        /// </summary>
        public event CreateRestorePlanEventHandler CreateRestorePlanUpdates;

        private BackupSetCollection backupSets;

        /// <summary>
        /// Gets the backup sets.
        /// </summary>
        /// <returns>Backup sets collection</returns>
        public BackupSetCollection BackupSets
        {
            get
            {
                if ((this.backupSets == null && this.ReadHeaderFromMedia) || (this.ReadHeaderFromMedia && this.backupMediaList.Dirty))
                {
                    backupSets = GetBackupSetFromDevices();
                    this.backupMediaList.Dirty = false;
                }
                else if (this.backupSets == null && !this.ReadHeaderFromMedia)
                {
                    backupSets = GetBackupSetFromMSDB();
                }
                return backupSets;
            }
        }

#endregion

#region Create Methods

        /// <summary>
        /// Creates the restore plan.
        /// </summary>
        /// <returns>Restore plan</returns>
        public RestorePlan CreateRestorePlan()
        {
            return CreateRestorePlan(new RestoreOptions());
        }

        /// <summary>
        /// Creates the restore plan.
        /// </summary>
        /// <param name="ro">The restore options.</param>
        /// <returns>Restore Plan</returns>
        public RestorePlan CreateRestorePlan(RestoreOptions ro)
        {
            RestorePlan plan = new RestorePlan(this.Server);
            plan.RestoreAction = RestoreActionType.Database;
            if (this.DatabaseName == null)
            {
                throw new SmoException(ExceptionTemplates.FormatPropertyNotSetExceptionText("DatabaseName"));
            }
            plan.DatabaseName = this.DatabaseName;
            //Get the backupsets for that database.
            if (this.Server.Version.Major < 9)
            {
                plan.AddRestoreOperation(createShilohPlan(this.BackupSets));
                if (plan.RestoreOperations.Count > 0 && this.RestoreToLastBackup == false)
                {
                    Restore res = plan.RestoreOperations.Last();
                    if (res.Action == RestoreActionType.Log)
                    {
                        res.ToPointInTime = Smo.SqlSmoObject.SqlDateString(this.RestoreToPointInTime);
                    }
                }
            }
            else
            {
                SelectBackupSetsForPlan(plan);
            }

            if (this.BackupTailLog && plan.TailLogBackupOperation == null)
            {
                TakeTailLogBackup(plan);
            }
            plan.SetRestoreOptions(ro);
            return plan;
        }

        /// <summary>
        /// Creates the plan for shiloh server .
        /// </summary>
        /// <param name="backupsets">The backupsets.</param>
        /// <returns>Backup sets to restore.</returns>
        private List<BackupSet> createShilohPlan(BackupSetCollection backupsets)
        {
            List<BackupSet> ret = new List<BackupSet>();
            BackupSet fullBackupSet;
            BackupSet diffBackupSet;
            DateTime lastBkStartDate;

            //Select full backup.
            IEnumerable<BackupSet> item;
            if (this.RestoreToLastBackup)
            {
                item = (from BackupSet bkset in backupsets
                        where bkset.BackupSetType == BackupSetType.Database
                        orderby bkset.BackupStartDate descending, bkset.ID descending
                        select bkset).Take(1);
            }
            else
            {
                item = (from BackupSet bkset in backupsets
                        where bkset.BackupSetType == BackupSetType.Database &&
                        bkset.BackupStartDate <= this.RestoreToPointInTime
                        orderby bkset.BackupStartDate descending, bkset.ID descending
                        select bkset).Take(1);
            }

            if (item.Count() == 0)
            {
                return ret;
            }
            fullBackupSet = item.ElementAt(0);
            lastBkStartDate = fullBackupSet.BackupStartDate;
            ret.Add(fullBackupSet);

            //Select Differential backup.
            if (this.RestoreToLastBackup)
            {
                item = (from BackupSet bkset in backupsets
                        where bkset.BackupSetType == BackupSetType.Differential &&
                        bkset.BackupStartDate >= lastBkStartDate
                        orderby bkset.BackupStartDate descending, bkset.ID descending
                        select bkset).Take(1);
            }
            else
            {
                item = (from BackupSet bkset in backupsets
                        where bkset.BackupSetType == BackupSetType.Differential &&
                        bkset.BackupStartDate <= this.RestoreToPointInTime &&
                        bkset.BackupStartDate >= lastBkStartDate
                        orderby bkset.BackupStartDate descending, bkset.ID descending
                        select bkset).Take(1);
            }
            if (item.Count() > 0)
            {
                diffBackupSet = item.ElementAt(0);
                lastBkStartDate = diffBackupSet.BackupStartDate;
                ret.Add(diffBackupSet);
            }

            //Select T-Log backups
            if (this.RestoreToLastBackup)
            {
                item = from BackupSet bkset in backupsets
                       where bkset.BackupSetType == BackupSetType.Log &&
                       bkset.BackupStartDate >= lastBkStartDate
                       orderby bkset.BackupStartDate, bkset.ID
                       select bkset;
            }
            else
            {
                item = from BackupSet bkset in backupsets
                       where bkset.BackupSetType == BackupSetType.Log &&
                       bkset.BackupStartDate <= this.RestoreToPointInTime &&
                       bkset.BackupStartDate >= lastBkStartDate
                       orderby bkset.BackupStartDate, bkset.ID
                       select bkset;
            }
            foreach (BackupSet bk in item)
            {
                ret.Add(bk);
                lastBkStartDate = bk.BackupStartDate;
            }

            if (!this.RestoreToLastBackup && this.RestoreToPointInTime > lastBkStartDate)
            {
                item = (from BackupSet bkset in backupsets
                        where bkset.BackupSetType == BackupSetType.Log &&
                        bkset.BackupStartDate > this.RestoreToPointInTime
                        orderby bkset.BackupStartDate ascending, bkset.ID ascending
                        select bkset).Take(1);
                if (item.Count() > 0)
                {
                    ret.Add(item.ElementAt(0));
                }
            }
            return ret;
        }

        /// <summary>
        /// Creates the plan assuming the recovery path is forked.
        /// </summary>
        /// <param name="plan"></param>
        /// <returns> Backup sets to restore</returns>
        private void SelectBackupSetsForPlan(RestorePlan plan)
        {
            List<BackupSet> selBackupSet = null;
            bool tailLogRestoreRequired = false;

            if (this.CreateRestorePlanUpdates != null)
            {
                this.CreateRestorePlanUpdates(null, new CreateRestorePlanEventArgs(DatabaseRestorePlannerSR.SelectingBackupSets));
            }

            // Does the point-in-time require a Tail-Log backup and restore.
            DateTime? tailLogStart = TailLogStartTime();
            if (!this.ReadHeaderFromMedia && !this.RestoreToLastBackup && tailLogStart.HasValue && this.RestoreToPointInTime > tailLogStart)
            {
                tailLogRestoreRequired = true;
            }
            // Or the point-in-time lies in a T-Log backup
            else if (!this.RestoreToLastBackup)
            {
                // Select the log whose coverage contains the requested time.
                // The backward walk below determines the compatible fork chain.
                foreach (BackupSet pointInTimeAnchor in FindLogBackupsContainingPointInTime())
                {
                    selBackupSet = TrySelectBackupSequence(pointInTimeAnchor);
                    if (selBackupSet != null)
                    {
                        break;
                    }
                }
            }

            if (selBackupSet == null)
            {
                BackupSet[] fallbackAnchors;
                if (this.RestoreToLastBackup)
                {
                    fallbackAnchors = (from BackupSet b in this.BackupSets
                                       where b.BackupSetType != BackupSetType.FileOrFileGroup &&
                                       b.BackupSetType != BackupSetType.FileOrFileGroupDifferential
                                       orderby b.LastLsn descending, b.ID descending, b.BackupStartDate descending
                                       select b).Take(1).ToArray();
                }
                else
                {
                    fallbackAnchors = (from BackupSet b in this.BackupSets
                                       where b.BackupSetType != BackupSetType.FileOrFileGroup &&
                                       b.BackupSetType != BackupSetType.FileOrFileGroupDifferential &&
                                       b.BackupStartDate <= this.RestoreToPointInTime
                                       orderby b.BackupStartDate descending, b.ID descending, b.LastLsn descending
                                       select b).ToArray();
                }

                if (fallbackAnchors.Length == 0)
                {
                    //No backups found.
                    return;
                }

                foreach (BackupSet fallbackAnchor in fallbackAnchors)
                {
                    selBackupSet = TrySelectBackupSequence(fallbackAnchor);
                    if (selBackupSet != null)
                    {
                        break;
                    }
                }

                if (selBackupSet == null)
                {
                    throw new SmoException(ExceptionTemplates.UnableToCreateRestoreSequence);
                }
            }

            plan.AddRestoreOperation(selBackupSet);

            if (!this.RestoreToLastBackup && plan.RestoreOperations.Count() > 0
                && plan.RestoreOperations.Last().Action == RestoreActionType.Log
                && plan.RestoreOperations.Last().BackupSet.BackupStartDate >= this.RestoreToPointInTime)
            {
                plan.RestoreOperations.Last().ToPointInTime = Smo.SqlSmoObject.SqlDateString(this.RestoreToPointInTime);
            }

            if (tailLogRestoreRequired)
            {
                this.BackupTailLog = true;
                TakeTailLogBackup(plan);
                TakeTailLogRestore(plan);
            }
        }

        private List<BackupSet> TrySelectBackupSequence(BackupSet anchor)
        {
            HashSet<Guid> failedBackupSetGuids = new HashSet<Guid>();
            HashSet<Guid> currentPathBackupSetGuids =
                new HashSet<Guid> { anchor.BackupSetGuid };
            // Share one ordered history across all DFS frames so deep log
            // chains retain O(N) backup references instead of O(N^2).
            BackupSet[] candidatePredecessors =
                (from BackupSet b in this.BackupSets
                 orderby b.LastLsn descending, b.ID descending, b.BackupStartDate descending
                 select b).ToArray();
            Dictionary<Guid, int> candidateIndexByGuid =
                candidatePredecessors
                    .Select((backupSet, index) => new { backupSet.BackupSetGuid, index })
                    .ToDictionary(item => item.BackupSetGuid, item => item.index);
            Stack<BackupSequenceSearchFrame> searchFrames =
                new Stack<BackupSequenceSearchFrame>();
            searchFrames.Push(new BackupSequenceSearchFrame(
                anchor,
                candidateIndexByGuid[anchor.BackupSetGuid] + 1));

            List<BackupSet> selectedBackupSets = null;
            while (searchFrames.Count > 0)
            {
                BackupSequenceSearchFrame frame = searchFrames.Peek();
                if (frame.BackupSet.BackupSetType == BackupSetType.Database)
                {
                    selectedBackupSets = searchFrames
                        .Select(f => f.BackupSet)
                        .ToList();
                    break;
                }

                BackupSet candidatePredecessor = null;
                while (frame.NextCandidateIndex < candidatePredecessors.Length)
                {
                    BackupSet candidate =
                        candidatePredecessors[frame.NextCandidateIndex++];
                    if (candidate.LastLsn > frame.BackupSet.LastLsn ||
                        candidate.ID > frame.BackupSet.ID ||
                        (!this.RestoreToLastBackup &&
                         candidate.BackupStartDate > this.RestoreToPointInTime) ||
                        failedBackupSetGuids.Contains(candidate.BackupSetGuid) ||
                        currentPathBackupSetGuids.Contains(candidate.BackupSetGuid))
                    {
                        continue;
                    }

                    Decimal stopLsn = 0m;
                    if (BackupSet.IsBackupSetsInSequence(
                        candidate,
                        frame.BackupSet,
                        ref stopLsn))
                    {
                        candidatePredecessor = candidate;
                        break;
                    }
                }

                if (candidatePredecessor != null)
                {
                    currentPathBackupSetGuids.Add(
                        candidatePredecessor.BackupSetGuid);
                    searchFrames.Push(
                        new BackupSequenceSearchFrame(
                            candidatePredecessor,
                            candidateIndexByGuid[candidatePredecessor.BackupSetGuid] + 1));
                    continue;
                }

                failedBackupSetGuids.Add(frame.BackupSet.BackupSetGuid);
                currentPathBackupSetGuids.Remove(frame.BackupSet.BackupSetGuid);
                searchFrames.Pop();
            }

            if (selectedBackupSets == null)
            {
                return null;
            }

            selectedBackupSets.ForEach(b => b.StopAtLsn = 0m);
            SetStopAtLsns(selectedBackupSets);

            // Remove a redundant forked transaction log backup.
            for (int i = 1; i < selectedBackupSets.Count; i++)
            {
                if (selectedBackupSets[i].StopAtLsn != 0m &&
                    selectedBackupSets[i - 1].LastLsn == selectedBackupSets[i].StopAtLsn)
                {
                    selectedBackupSets.RemoveAt(i);
                    break;
                }
            }

            return selectedBackupSets;
        }

        private static void SetStopAtLsns(List<BackupSet> selectedBackupSets)
        {
            for (int i = 0; i < selectedBackupSets.Count - 1; i++)
            {
                Decimal stopLsn = 0m;
                if (BackupSet.IsBackupSetsInSequence(
                    selectedBackupSets[i],
                    selectedBackupSets[i + 1],
                    ref stopLsn))
                {
                    selectedBackupSets[i].StopAtLsn = stopLsn;
                }
            }
        }

        private sealed class BackupSequenceSearchFrame
        {
            internal BackupSequenceSearchFrame(
                BackupSet backupSet,
                int nextCandidateIndex)
            {
                this.BackupSet = backupSet;
                this.NextCandidateIndex = nextCandidateIndex;
            }

            internal BackupSet BackupSet { get; }

            internal int NextCandidateIndex { get; set; }
        }

        /// <summary>
        /// Determines whether it's possible to do a tail-log backup before restoring the database.
        /// </summary>
        /// <param name="databaseName">The database.</param>
        /// <returns>
        /// 	<c>true</c> if it's possible to do a tail-log backup before restoring the database; otherwise, <c>false</c>.
        /// </returns>
        public bool IsTailLogBackupPossible(string databaseName)
        {
            if (string.IsNullOrEmpty(databaseName))
            {
                return false;
            }
            if (this.Server.Version.Major < 9 || String.IsNullOrEmpty(this.DatabaseName))
            {
                return false;
            }

            Database db = this.Server.Databases[databaseName];
            if (db == null)
            {
                return false;
            }
            else
            {
                db.Refresh();
            }

            if (db.Status != DatabaseStatus.Normal && db.Status != DatabaseStatus.Suspect && db.Status != DatabaseStatus.EmergencyMode)
            {
                return false;
            }
            if (db.RecoveryModel == RecoveryModel.Full || db.RecoveryModel == RecoveryModel.BulkLogged)
            {
                return true;
            }
            return false;
        }


        /// <summary>
        /// Determines whether it's possible to do a tail-log backup with NORECOVERY before restoring the database.
        /// </summary>
        /// <param name="databaseName">The database.</param>
        /// <returns>
        /// 	<c>true</c> if it's possible to do a tail-log backup with NORECOVERY before restoring the database; otherwise, <c>false</c>.
        /// </returns>
        public bool IsTailLogBackupWithNoRecoveryPossible(string databaseName)
        {
            if (string.IsNullOrEmpty(databaseName))
            {
                return false;
            }
            if (!IsTailLogBackupPossible(databaseName))
            {
                return false;
            }

            Database db = this.Server.Databases[databaseName];
            if (db == null)
            {
                return false;
            }
            if (db.ServerVersion.Major > 10 && db.DatabaseEngineType == DatabaseEngineType.Standalone && !String.IsNullOrEmpty(db.AvailabilityGroupName))
            {
                return false;
            }
            if (db.DatabaseEngineType == DatabaseEngineType.Standalone && db.IsMirroringEnabled)
            {
                return false;
            }
            return true;
        }

        // Select the log whose coverage contains the requested time, then
        // let IsBackupSetsInSequence choose the compatible predecessor chain.
        //
        // 1. Normal chain
        //
        //    Full ---- Log1 ---- Log2 ---- Log3
        //                         ^ PIT
        //
        //    Log2 is the anchor. The backward walk selects Log1 and Full.
        //
        // 2. Separate recovery forks with overlapping LSN ranges
        //
        //                    /---- OldLog1 ---- OldLog2 (higher LastLsn)
        //    Common history <
        //                    \---- NewLog1 ---- NewLog2
        //                                      ^ PIT
        //
        //    Time coverage selects NewLog2 before LSN ordering, preventing
        //    the old fork's higher LastLsn from selecting OldLog2.
        //
        // 3. A log backup crossing a recovery-fork transition
        //
        //    Old predecessor ---- [ Crossing log: OldFork -> NewFork ]
        //                              ^ ForkPointLsn
        //                         New-fork predecessor
        //
        //    The crossing log remains a valid anchor for points covered by
        //    it. Predecessors taken after the PIT are excluded, and
        //    IsBackupSetsInSequence uses FirstRecoveryForkID,
        //    RecoveryForkID, and ForkPointLsn to select the compatible side.
        //
        // Index exact LSN predecessors once so every recovery path can be
        // searched without imposing a fixed candidate limit. Crossing logs
        // require full-history scans for predecessors on either side of the
        // fork point.
        private IEnumerable<BackupSet> FindLogBackupsContainingPointInTime()
        {
            ILookup<Decimal, BackupSet> backupSetsByLastLsn =
                this.BackupSets.Cast<BackupSet>().ToLookup(b => b.LastLsn);
            BackupSet[] databaseBackupSets =
                this.BackupSets.Cast<BackupSet>()
                    .Where(b => b.BackupSetType == BackupSetType.Database ||
                                b.BackupSetType == BackupSetType.Differential)
                    .ToArray();

            return from BackupSet backupSet in this.BackupSets
                   where backupSet.BackupSetType == BackupSetType.Log &&
                         backupSet.BackupStartDate >= this.RestoreToPointInTime
                   orderby backupSet.BackupStartDate, backupSet.ID descending
                   where GetLogCoverageStartTime(
                             backupSet,
                             backupSetsByLastLsn,
                             databaseBackupSets) < this.RestoreToPointInTime
                   select backupSet;
        }

        private DateTime? GetLogCoverageStartTime(
            BackupSet logBackup,
            ILookup<Decimal, BackupSet> backupSetsByLastLsn,
            BackupSet[] databaseBackupSets)
        {
            // A crossing log can have compatible predecessors on both sides of
            // its fork point. The earliest one marks the start of its full coverage.
            IEnumerable<BackupSet> candidates = logBackup.ForkPointLsn == 0m
                ? backupSetsByLastLsn[logBackup.FirstLsn].Concat(databaseBackupSets)
                : this.BackupSets.Cast<BackupSet>();

            return (from BackupSet b in candidates
                    where b.BackupSetGuid != logBackup.BackupSetGuid &&
                    b.BackupStartDate < logBackup.BackupStartDate &&
                    BackupSet.IsBackupSetsInSequence(b, logBackup)
                    select (DateTime?)b.BackupStartDate).Min();
        }


        private DateTime? GetLastRestoreDateTime()
        {
            string query = string.Format(SmoApplication.DefaultCulture,
                 "SELECT TOP(1) restore_date FROM msdb.dbo.restorehistory WHERE destination_database_name = N'{0}' ORDER BY restore_date DESC",
                 SqlSmoObject.SqlString(this.DatabaseName));

            DateTime? lastRestoreTime = null;
            DataSet ds = this.Server.ExecutionManager.ExecuteWithResults(query);
            if (ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                if (!(ds.Tables[0].Rows[0]["restore_date"] is DBNull))
                {
                    lastRestoreTime = (DateTime)ds.Tables[0].Rows[0]["restore_date"];
                }
            }
            return lastRestoreTime;
        }

        /// <summary>
        /// Gives the Tail-log start time coverage.
        /// </summary>
        /// <returns></returns>
        public DateTime? TailLogStartTime()
        {
            if (this.IsTailLogBackupPossible(this.DatabaseName) && !this.ReadHeaderFromMedia)
            {
                DateTime? lastRestoreDateTime = GetLastRestoreDateTime();

                if (lastRestoreDateTime == null)
                {
                    lastRestoreDateTime = DateTime.MinValue;
                }

                var item = (from BackupSet bkset in this.BackupSets
                            where
                                bkset.BackupStartDate >= lastRestoreDateTime &&
                                bkset.BackupSetType == BackupSetType.Log
                            orderby
                                bkset.BackupStartDate descending
                            select
                                bkset.BackupStartDate).Take(1);

                if (item.Count() == 0)
                {
                    item = (from BackupSet bkset in this.BackupSets
                            where
                                bkset.BackupStartDate >= lastRestoreDateTime &&
                                (bkset.BackupSetType == BackupSetType.Differential ||
                                 bkset.BackupSetType == BackupSetType.Database) &&
                                 bkset.IsCopyOnly == false
                            orderby
                                bkset.BackupStartDate ascending
                            select
                                bkset.BackupStartDate).Take(1);
                }
                if (item.Count() > 0)
                {
                    return item.ElementAt(0);
                }
            }
            return null;
        }

        /// <summary>
        /// Takes the tail log backup.
        /// </summary>
        /// <param name="plan">The plan.</param>
        private void TakeTailLogBackup(RestorePlan plan)
        {
            if (string.IsNullOrEmpty(this.TailLogBackupFile))
            {
                throw new PropertyNotSetException("TailLogBackupFile");
            }
            Backup bk = new Backup();
            bk.Database = this.DatabaseName;
            bk.Action = BackupActionType.Log;
            bk.NoRecovery = this.TailLogWithNoRecovery;
            bk.BackupSetName = System.IO.Path.GetFileNameWithoutExtension(this.TailLogBackupFile);
            if (this.IsBackupDeviceUrl())
            {
                bk.Devices.Add(new BackupDeviceItem(this.TailLogBackupFile, DeviceType.Url));
            }
            else
            {
                bk.Devices.Add(new BackupDeviceItem(this.TailLogBackupFile, DeviceType.File));
            }
            bk.NoRewind = true;
            plan.TailLogBackupOperation = bk;
        }

        /// <summary>
        /// Takes the tail log restore.
        /// </summary>
        /// <param name="plan">The plan.</param>
        private void TakeTailLogRestore(RestorePlan plan)
        {
            if (string.IsNullOrEmpty(this.TailLogBackupFile))
            {
                throw new PropertyNotSetException("TailLogBackupFile");
            }
            Restore restore = new Restore();
            restore.Database = this.DatabaseName;
            restore.Action = RestoreActionType.Log;
            if (this.IsBackupDeviceUrl())
            {
                restore.Devices.Add(new BackupDeviceItem(this.TailLogBackupFile, DeviceType.Url));
            }
            else
            {
                restore.Devices.Add(new BackupDeviceItem(this.TailLogBackupFile, DeviceType.File));
            }
            restore.ToPointInTime = Smo.SqlSmoObject.SqlDateString(this.RestoreToPointInTime);
            plan.RestoreOperations.Add(restore);
        }

        /// <summary>
        /// Check whether the backup media is in URL
        /// </summary>
        private bool IsBackupDeviceUrl()
        {
            Uri testUri;
            return Uri.TryCreate(this.TailLogBackupFile, UriKind.Absolute, out testUri) && (testUri.Scheme != Uri.UriSchemeFile);
        }

#endregion

#region private and internal methods

        /// <summary>
        /// Gets the backup set from MSDB.
        /// </summary>
        /// <returns>BackupSetCollection</returns>
        private BackupSetCollection GetBackupSetFromMSDB()
        {
            return new BackupSetCollection(this.Server, this.DatabaseName, true, IncludeSnapshotBackups);
        }

        /// <summary>
        /// Gets the error that occurred while reading the bachup devices
        /// </summary>
        /// <returns>An Exception including the error message</returns>
        public Exception GetBackupDeviceReadErrors()
        {
            if (this.backupDeviceReadErrors.Count() == 0)
            {
                return null;
            }
            StringBuilder sb = new StringBuilder();
            foreach (Exception e in this.backupDeviceReadErrors)
            {
                sb.Append(e.Message + "\t");
            }
            return new Exception(sb.ToString());
        }

        private List<Exception> backupDeviceReadErrors = new List<Exception>();
        /// <summary>
        /// Gets the backup set from devices.
        /// </summary>
        /// <returns>BackupSetCollection</returns>
        private BackupSetCollection GetBackupSetFromDevices()
        {
            this.backupDeviceReadErrors.Clear();
            BackupSetCollection bkSetColl = new BackupSetCollection(this.Server, this.DatabaseName, false, IncludeSnapshotBackups);
            List<BackupMediaSet> bkMediaSetList = new List<BackupMediaSet>();
            Dictionary<Guid, List<BackupDeviceItem>> dict = new Dictionary<Guid, List<BackupDeviceItem>>();
            foreach (BackupDeviceItem bkDeviceItem in this.BackupMediaList)
            {
                try
                {
                    if (this.CreateRestorePlanUpdates != null)
                    {
                        string bkDeviceName = (bkDeviceItem.Name != null)? bkDeviceItem.Name : string.Empty;
                        this.CreateRestorePlanUpdates(null, new CreateRestorePlanEventArgs(
                            string.Format(CultureInfo.InvariantCulture,"{0} - {1}", DatabaseRestorePlannerSR.IdentifyingMediaSets,bkDeviceName)));
                    }
                    Guid tguid = GetMediaSetGuid(bkDeviceItem);
                    if (tguid == new Guid())
                    {
                        tguid = System.Guid.NewGuid();
                        while (dict.ContainsKey(tguid))
                        {
                            tguid = System.Guid.NewGuid();
                        }
                    }
                    if (dict.ContainsKey(tguid))
                    {
                        dict[tguid].Add(bkDeviceItem);
                    }
                    else
                    {
                        List<BackupDeviceItem> list = new List<BackupDeviceItem>();
                        list.Add(bkDeviceItem);
                        dict.Add(tguid, list);
                    }
                }
                catch (ExecutionFailureException ex)
                {
                    backupDeviceReadErrors.Add(ex);
                }
            }

            foreach (List<BackupDeviceItem> list in dict.Values)
            {
                try
                {
                    List<BackupMedia> bkMediaList = backupMediaObjectList(list);
                    BackupMediaSet bkMediaSet = new BackupMediaSet(this.Server, bkMediaList);
                    if (this.CreateRestorePlanUpdates != null)
                    {
                        string mediaName = (bkMediaList.Count > 0 && bkMediaList[0].MediaName != null) ? bkMediaList[0].MediaName : string.Empty;
                        this.CreateRestorePlanUpdates(null, new CreateRestorePlanEventArgs(
                            string.Format(CultureInfo.InvariantCulture, "{0} - {1}", DatabaseRestorePlannerSR.ReadingBackupSetHeader, mediaName)));
                    }
                    List<BackupSet> bkSetList = bkMediaSet.ReadBackupSetHeader();
                    foreach (BackupSet bkSet in bkSetList)
                    {
                        if (this.Server.GetStringComparer().Compare(bkSet.DatabaseName, this.DatabaseName) == 0)
                        {
                            bkSetColl.backupsetList.Add(bkSet);
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (ex is BackupMediaSet.IncompleteBackupMediaSetException)
                    {
                        backupDeviceReadErrors.Add(ex);
                    }
                }

            }
            return bkSetColl;
        }

        private List<BackupMedia> backupMediaObjectList(List<BackupDeviceItem> list)
        {
            List<BackupMedia> ret = new List<BackupMedia>();
            foreach (BackupDeviceItem bkdevice in list)
            {
                try
                {
                    ret.Add(bkdevice.BackupMedia);
                }
                catch (ExecutionFailureException) { } //Ignore the devices whose headers are unreadable.
            }
            return ret;
        }

        /// <summary>
        /// Gets the media set GUID.
        /// </summary>
        /// <param name="bkDeviceItem">The backup device item.</param>
        /// <returns></returns>
        internal Guid GetMediaSetGuid(BackupDeviceItem bkDeviceItem)
        {
            Guid guid = new Guid();
            DataTable dt = bkDeviceItem.DeviceLabel(this.Server);
            if (dt != null && dt.Rows.Count > 0)
            {
                if (dt.Rows[0]["MediaSetId"] is Guid)
                {
                    guid = (Guid)dt.Rows[0]["MediaSetId"];
                }
                else if(dt.Rows[0]["MediaSetId"] is string)
                {
                    guid = new Guid(dt.Rows[0]["MediaSetId"] as string);
                }
            }
            return guid;
        }

        /// <summary>
        /// Refreshes the backup sets.
        /// </summary>
        /// <returns></returns>
        public bool RefreshBackupSets()
        {
            this.backupSets = null;
            if (this.BackupSets != null)
            {
                return true;
            }
            return false;
        }

#endregion


#region private classes

        private class BackupDeviceCollection : ICollection<BackupDeviceItem>
        {
            public bool Dirty = true;
            ICollection<BackupDeviceItem> items = new List<BackupDeviceItem>();

            public void Add(BackupDeviceItem item)
            {
                var match = from BackupDeviceItem bkdev in items
                            where bkdev.Name.Equals(item.Name) &&
                            bkdev.DeviceType == item.DeviceType
                            select bkdev;
                if (match.Count() == 0)
                {
                    this.Dirty = true;
                    items.Add(item);
                }
            }

            public void Clear()
            {
                this.Dirty = true;
                items.Clear();
            }

            public bool Remove(BackupDeviceItem item)
            {
                this.Dirty = true;
                return items.Remove(item);
            }

            public bool Contains(BackupDeviceItem item)
            {
                return items.Contains(item);
            }

            public void CopyTo(BackupDeviceItem[] array, int arrayIndex)
            {
                items.CopyTo(array, arrayIndex);
            }

            public int Count
            {
                get { return items.Count; }
            }

            public bool IsReadOnly
            {
                get { return items.IsReadOnly; }
            }

            public IEnumerator<BackupDeviceItem> GetEnumerator()
            {
                return items.GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator()
            {
                return ((List<BackupDeviceItem>)items as IEnumerable).GetEnumerator();
            }
        }

#endregion
    }
}
