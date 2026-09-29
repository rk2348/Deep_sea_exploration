using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DeepSea
{
    [Serializable]
    public class ScoreRecord
    {
        public int playNumber;
        public string playerName;
        public string playedAt;
        public int score;
        public int discovered;
        public int total;
        public float seconds;
        public string result;
        public float maxDepth;
        public bool vr;
    }

    /// <summary>
    /// プレイ記録の保存と読み込み。
    /// scores.json (ランキング用の本体) と scores.csv (Excel 等で開ける控え) を persistentDataPath に書き出す。
    /// </summary>
    public class ScoreBoard
    {
        [Serializable]
        class Data
        {
            public int nextPlayNumber = 1;
            public List<ScoreRecord> records = new List<ScoreRecord>();
        }

        const string CsvHeader = "プレイ番号,名前,日時,スコア,発見数,全発見物,時間(秒),結果,最大深度(m),VR\r\n";

        public static string Folder => Application.persistentDataPath;
        public static string JsonPath => Path.Combine(Folder, "scores.json");
        public static string CsvPath => Path.Combine(Folder, "scores.csv");

        Data data = new Data();

        public int NextPlayNumber => data.nextPlayNumber;
        public int Count => data.records.Count;

        public ScoreBoard() => Load();

        /// <summary>スコアの高い順 (同点なら時間が短い順、先にプレイした順)。</summary>
        public List<ScoreRecord> Ranked() =>
            data.records.OrderByDescending(r => r.score).ThenBy(r => r.seconds).ThenBy(r => r.playNumber).ToList();

        public int RankOf(ScoreRecord record) => Ranked().IndexOf(record) + 1;

        public ScoreRecord Add(ScoreRecord record)
        {
            record.playNumber = data.nextPlayNumber++;
            record.playedAt = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss");
            data.records.Add(record);
            Save();
            AppendCsv(record);
            return record;
        }

        /// <summary>現在の記録をバックアップしてから、ランキングを空にする。</summary>
        public void ResetWithBackup()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            try
            {
                if (File.Exists(JsonPath)) File.Move(JsonPath, Path.Combine(Folder, $"scores_backup_{stamp}.json"));
                if (File.Exists(CsvPath)) File.Move(CsvPath, Path.Combine(Folder, $"scores_backup_{stamp}.csv"));
            }
            catch (Exception e)
            {
                Debug.LogError("[ScoreBoard] バックアップに失敗: " + e.Message);
                return;
            }
            data = new Data();
            Save();
            Debug.Log("[ScoreBoard] ランキングをリセットしました (バックアップ: " + stamp + ")");
        }

        void Load()
        {
            try
            {
                if (File.Exists(JsonPath))
                    data = JsonUtility.FromJson<Data>(File.ReadAllText(JsonPath, Encoding.UTF8)) ?? new Data();
            }
            catch (Exception e)
            {
                // 壊れたファイルは退避して新しく始める
                Debug.LogError("[ScoreBoard] scores.json を読めませんでした: " + e.Message);
                try { File.Copy(JsonPath, Path.Combine(Folder, $"scores_broken_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true); }
                catch (Exception) { /* 退避できなくても続行 */ }
                data = new Data();
            }
            if (data.records == null) data.records = new List<ScoreRecord>();
            int maxNumber = data.records.Count > 0 ? data.records.Max(r => r.playNumber) : 0;
            data.nextPlayNumber = Mathf.Max(data.nextPlayNumber, maxNumber + 1);
            Debug.Log($"[ScoreBoard] {data.records.Count} 件の記録を読み込みました: {JsonPath}");
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                // 書き込み中の電源断などで壊れないよう、一時ファイルに書いてから置き換える
                string tmp = JsonPath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true), new UTF8Encoding(false));
                if (File.Exists(JsonPath)) File.Replace(tmp, JsonPath, null);
                else File.Move(tmp, JsonPath);
            }
            catch (Exception e)
            {
                Debug.LogError("[ScoreBoard] 保存に失敗: " + e.Message);
            }
        }

        void AppendCsv(ScoreRecord r)
        {
            try
            {
                if (!File.Exists(CsvPath)) File.WriteAllText(CsvPath, CsvHeader, new UTF8Encoding(true)); // Excel 用に BOM 付き
                string line = string.Join(",",
                    r.playNumber, Csv(r.playerName), r.playedAt, r.score, r.discovered, r.total,
                    r.seconds.ToString("0"), Csv(r.result), r.maxDepth.ToString("0"), r.vr ? "VR" : "PC") + "\r\n";
                File.AppendAllText(CsvPath, line, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[ScoreBoard] CSV の書き込みに失敗: " + e.Message);
            }
        }

        static string Csv(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
