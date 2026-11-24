using System;
using System.Collections.Generic;
using ShapesBattler.Presentation.Game;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;

namespace ShapesBattler.Presentation.Editor
{
    /// <summary>
    /// Тексты узлов дерева в таблице <c>Upgrades</c> для окна редактора: заводит, переименовывает и удаляет ключи
    /// <c>{id}.name / .desc / .bonus</c> во всех локалях вместе с узлом.
    /// </summary>
    /// <remarks>
    /// Ключи живут сразу на EN и RU (code-standards §7), а тест <c>EveryMetaScreenKeyAndNodeKeyIsTranslatedInEveryLocale</c>
    /// краснеет на узле без текстов. Поэтому добавление узла в окне сразу кладёт строки-заготовки, а переименование id
    /// тащит ключи за собой: иначе переименованный узел терял бы перевод, а старые ключи оставались сиротами.
    /// </remarks>
    internal static class UpgradeTexts
    {
        /// <summary>Суффиксы ключей узла: имя, описание, бонус за максимум.</summary>
        public static readonly string[] Suffixes = { ".name", ".desc", ".bonus" };

        /// <summary>Коллекция таблиц <c>Upgrades</c>; бросает, если её нет — это поломка проекта, а не данных.</summary>
        public static StringTableCollection Collection =>
            LocalizationEditorSettings.GetStringTableCollection(MetaText.UpgradesTable)
            ?? throw new InvalidOperationException($"String table collection '{MetaText.UpgradesTable}' is missing.");

        /// <summary>Записывает таблицы в Undo перед правкой.</summary>
        public static void Record(string undoName)
        {
            StringTableCollection collection = Collection;
            var targets = new List<UnityEngine.Object> { collection.SharedData };
            foreach (StringTable table in collection.StringTables) targets.Add(table);
            Undo.RecordObjects(targets.ToArray(), undoName);
        }

        /// <summary>Заготовки текстов нового узла во всех локалях.</summary>
        public static void Add(string id)
        {
            foreach (StringTable table in Collection.StringTables)
            {
                bool ru = table.LocaleIdentifier.Code.StartsWith("ru", StringComparison.Ordinal);
                Set(table, id + ".name", ru ? "Новое улучшение" : "New upgrade");
                Set(table, id + ".desc", "+{0}");
                Set(table, id + ".bonus", "+{0}");
            }
        }

        /// <summary>Переносит тексты узла на новый id.</summary>
        public static void Rename(string oldId, string newId)
        {
            StringTableCollection collection = Collection;
            foreach (string suffix in Suffixes)
            {
                if (collection.SharedData.Contains(oldId + suffix)) collection.SharedData.RenameKey(oldId + suffix, newId + suffix);
            }

            MarkDirty(collection);
        }

        /// <summary>Убирает тексты узла из всех локалей.</summary>
        public static void Remove(string id)
        {
            StringTableCollection collection = Collection;
            foreach (string suffix in Suffixes)
            {
                SharedTableData.SharedTableEntry entry = collection.SharedData.GetEntry(id + suffix);
                if (entry == null) continue;

                foreach (StringTable table in collection.StringTables) table.RemoveEntry(entry.Id);
                collection.SharedData.RemoveKey(id + suffix);
            }

            MarkDirty(collection);
        }

        /// <summary>Текст ключа в таблице; пусто, если ключа нет.</summary>
        public static string Get(StringTable table, string key) => table.GetEntry(key)?.Value ?? string.Empty;

        /// <summary>Пишет текст ключа, заводя ключ при необходимости.</summary>
        public static void Set(StringTable table, string key, string value)
        {
            StringTableEntry entry = table.GetEntry(key);
            if (entry == null) table.AddEntry(key, value);
            else entry.Value = value;

            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);
        }

        private static void MarkDirty(StringTableCollection collection)
        {
            EditorUtility.SetDirty(collection.SharedData);
            foreach (StringTable table in collection.StringTables) EditorUtility.SetDirty(table);
        }
    }
}
