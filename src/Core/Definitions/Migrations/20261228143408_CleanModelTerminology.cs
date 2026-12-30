using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Definitions.Migrations
{
    /// <inheritdoc />
    public partial class CleanModelTerminology : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve the wave format from the old nested sound data before flattening it.
            migrationBuilder.Sql(
                """
                UPDATE ObjSound
                SET SoundObjectData = CASE
                    WHEN json_valid(SoundObjectData) AND json_extract(SoundObjectData, '$.PcmHeader') IS NOT NULL
                        THEN json_extract(SoundObjectData, '$.PcmHeader')
                    ELSE '{}'
                END;
                """);

            migrationBuilder.RenameColumn(
                name: "SoundObjectData",
                table: "ObjSound",
                newName: "Format");

            migrationBuilder.RenameColumn(
                name: "ShouldLoop",
                table: "ObjSound",
                newName: "Loop");

            migrationBuilder.DropColumn(
                name: "NumUnkStructs",
                table: "ObjSound");

            migrationBuilder.DropColumn(
                name: "UnkData",
                table: "ObjSound");

            // Fold the separate max-cargo values and compatible-category lists into one structured slot list.
            migrationBuilder.Sql(
                """
                UPDATE ObjVehicle
                SET MaxCargo = (
                    SELECT json_group_array(json_object(
                        'MaxCargo', slot.value,
                        'Categories', json(CASE WHEN json_valid(category.value) THEN category.value ELSE '[]' END))
                        ORDER BY slot.key)
                    FROM json_each(ObjVehicle.MaxCargo) AS slot
                    LEFT JOIN json_each(
                        CASE WHEN json_valid(ObjVehicle.CompatibleCargoCategories)
                            THEN ObjVehicle.CompatibleCargoCategories
                            ELSE '[]'
                        END) AS category ON category.key = slot.key
                    WHERE slot.value > 0
                      AND json_array_length(CASE WHEN json_valid(category.value) THEN category.value ELSE '[]' END) > 0
                )
                WHERE json_valid(ObjVehicle.MaxCargo) AND json_type(ObjVehicle.MaxCargo) = 'array';
                """);

            migrationBuilder.RenameColumn(
                name: "MaxCargo",
                table: "ObjVehicle",
                newName: "CargoSlots");

            migrationBuilder.DropColumn(
                name: "CompatibleCargoCategories",
                table: "ObjVehicle");

            migrationBuilder.DropColumn(
                name: "NumCarComponents",
                table: "ObjVehicle");

            migrationBuilder.DropColumn(
                name: "NumSimultaneousCargoTypes",
                table: "ObjVehicle");

            // Combine the flat building cargo columns into structured per-slot lists.
            migrationBuilder.AddColumn<string>(
                name: "ProducedCargo",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ConsumedCargo",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.Sql(
                """
                UPDATE ObjBuilding
                SET ProducedCargo = COALESCE((
                    SELECT json_group_array(json_object(
                        'Cargo', json(CASE WHEN json_valid(header.value) THEN header.value ELSE '{}' END),
                        'ProductionThreshold', COALESCE(threshold.value, 0),
                        'Quantity', COALESCE(quantity.value, 0))
                        ORDER BY header.key)
                    FROM json_each(CASE WHEN json_valid(ObjBuilding.ProducedCargoType) THEN ObjBuilding.ProducedCargoType ELSE '[]' END) AS header
                    LEFT JOIN json_each(CASE WHEN json_valid(ObjBuilding.ProducedQuantity) THEN ObjBuilding.ProducedQuantity ELSE '[]' END) AS threshold
                        ON threshold.key = header.key
                    LEFT JOIN json_each(CASE WHEN json_valid(ObjBuilding.ProducedCargoQuantity) THEN ObjBuilding.ProducedCargoQuantity ELSE '[]' END) AS quantity
                        ON quantity.key = header.key
                ), '[]'),
                ConsumedCargo = COALESCE((
                    SELECT json_group_array(json_object(
                        'Cargo', json(CASE WHEN json_valid(header.value) THEN header.value ELSE '{}' END),
                        'Quantity', COALESCE(quantity.value, 0))
                        ORDER BY header.key)
                    FROM json_each(CASE WHEN json_valid(ObjBuilding.ConsumedCargoType) THEN ObjBuilding.ConsumedCargoType ELSE '[]' END) AS header
                    LEFT JOIN json_each(CASE WHEN json_valid(ObjBuilding.ConsumedCargoQuantity) THEN ObjBuilding.ConsumedCargoQuantity ELSE '[]' END) AS quantity
                        ON quantity.key = header.key
                ), '[]');
                """);

            migrationBuilder.DropColumn(
                name: "ConsumedCargoQuantity",
                table: "ObjBuilding");

            migrationBuilder.DropColumn(
                name: "ConsumedCargoType",
                table: "ObjBuilding");

            migrationBuilder.DropColumn(
                name: "ProducedCargoQuantity",
                table: "ObjBuilding");

            migrationBuilder.DropColumn(
                name: "ProducedCargoType",
                table: "ObjBuilding");

            migrationBuilder.DropColumn(
                name: "ProducedQuantity",
                table: "ObjBuilding");

            // Building variations and industry animations are now structured objects rather than raw byte arrays.
            migrationBuilder.Sql(
                """
                UPDATE ObjBuilding
                SET BuildingComponents = json_set(
                        BuildingComponents,
                        '$.BuildingVariations',
                        (SELECT json_group_array(json_object('PartIndices', json(slot.value)) ORDER BY slot.key)
                         FROM json_each(json_extract(ObjBuilding.BuildingComponents, '$.BuildingVariations')) AS slot))
                WHERE json_valid(BuildingComponents)
                  AND json_type(BuildingComponents, '$.BuildingVariations') = 'array'
                  AND json_array_length(json_extract(BuildingComponents, '$.BuildingVariations')) > 0
                  AND json_type(json_extract(BuildingComponents, '$.BuildingVariations'), '$[0]') = 'array';
                """);

            migrationBuilder.Sql(
                """
                UPDATE ObjBuilding
                SET ElevatorHeightSequences = (
                    SELECT json_group_array(
                        CASE
                            WHEN json_valid(slot.value) THEN
                                CASE
                                    WHEN json_type(slot.value) = 'array' THEN json_object('Heights', json(slot.value))
                                    WHEN json_type(slot.value) = 'object' THEN json(slot.value)
                                    ELSE slot.value
                                END
                            ELSE slot.value
                        END
                        ORDER BY slot.key)
                    FROM json_each(ObjBuilding.ElevatorHeightSequences) AS slot)
                WHERE json_valid(ElevatorHeightSequences)
                  AND json_type(ElevatorHeightSequences) = 'array'
                  AND NOT EXISTS (
                      SELECT 1 FROM json_each(ObjBuilding.ElevatorHeightSequences)
                      WHERE type = 'text');
                """);

            // Legacy elevator sequences were List<byte[]> and serialised as an array of base64 strings.
            // Decode each one into { "Heights": [...] } while preserving sequence order.
            migrationBuilder.Sql(
                """
                WITH RECURSIVE
                base64(ch, value) AS (
                    VALUES ('A', 0), ('B', 1), ('C', 2), ('D', 3), ('E', 4), ('F', 5), ('G', 6), ('H', 7),
                           ('I', 8), ('J', 9), ('K', 10), ('L', 11), ('M', 12), ('N', 13), ('O', 14), ('P', 15),
                           ('Q', 16), ('R', 17), ('S', 18), ('T', 19), ('U', 20), ('V', 21), ('W', 22), ('X', 23),
                           ('Y', 24), ('Z', 25), ('a', 26), ('b', 27), ('c', 28), ('d', 29), ('e', 30), ('f', 31),
                           ('g', 32), ('h', 33), ('i', 34), ('j', 35), ('k', 36), ('l', 37), ('m', 38), ('n', 39),
                           ('o', 40), ('p', 41), ('q', 42), ('r', 43), ('s', 44), ('t', 45), ('u', 46), ('v', 47),
                           ('w', 48), ('x', 49), ('y', 50), ('z', 51), ('0', 52), ('1', 53), ('2', 54), ('3', 55),
                           ('4', 56), ('5', 57), ('6', 58), ('7', 59), ('8', 60), ('9', 61), ('+', 62), ('/', 63),
                           ('=', 0)
                ),
                decoded(row_id, source, element_index, element_count, out, encoded, pos, item, done) AS (
                    SELECT b.rowid, b.ElevatorHeightSequences, 0, json_array_length(b.ElevatorHeightSequences), '[',
                           CAST(json_extract(b.ElevatorHeightSequences, '$[0]') AS TEXT), 1, '[',
                           CASE WHEN json_array_length(b.ElevatorHeightSequences) = 0 THEN 1 ELSE 0 END
                    FROM ObjBuilding b
                    WHERE json_valid(b.ElevatorHeightSequences)
                      AND json_type(b.ElevatorHeightSequences) = 'array'
                      AND EXISTS (SELECT 1 FROM json_each(b.ElevatorHeightSequences) WHERE type = 'text')
                    UNION ALL
                    SELECT d.row_id,
                           d.source,
                           d.element_index + CASE WHEN d.pos <= length(d.encoded) THEN 0 ELSE 1 END,
                           d.element_count,
                           CASE WHEN d.pos <= length(d.encoded) THEN d.out
                                ELSE d.out
                                     || CASE WHEN d.element_index > 0 THEN ',' ELSE '' END
                                     || '{"Heights":' || d.item || ']}'
                                     || CASE WHEN d.element_index + 1 >= d.element_count THEN ']' ELSE '' END
                           END,
                           CASE WHEN d.pos <= length(d.encoded) THEN d.encoded
                                WHEN d.element_index + 1 < d.element_count
                                     THEN CAST(json_extract(d.source, '$[' || (d.element_index + 1) || ']') AS TEXT)
                                ELSE ''
                           END,
                           CASE WHEN d.pos <= length(d.encoded) THEN d.pos + 4 ELSE 1 END,
                           CASE WHEN d.pos <= length(d.encoded)
                                THEN d.item
                                     || CASE WHEN d.pos > 1 THEN ',' ELSE '' END
                                     || CAST(((c0.value << 2) | (c1.value >> 4)) AS TEXT)
                                     || CASE WHEN c2.ch = '=' THEN ''
                                             ELSE ',' || CAST((((c1.value & 15) << 4) | (c2.value >> 2)) AS TEXT)
                                        END
                                     || CASE WHEN c2.ch = '=' THEN ''
                                             WHEN c3.ch = '=' THEN ''
                                             ELSE ',' || CAST((((c2.value & 3) << 6) | c3.value) AS TEXT)
                                        END
                                ELSE '['
                           END,
                           CASE WHEN d.pos <= length(d.encoded) THEN 0
                                WHEN d.element_index + 1 >= d.element_count THEN 1
                                ELSE 0
                           END
                    FROM decoded d
                    LEFT JOIN base64 c0 ON d.pos <= length(d.encoded) AND c0.ch = substr(d.encoded, d.pos, 1)
                    LEFT JOIN base64 c1 ON d.pos <= length(d.encoded) AND c1.ch = substr(d.encoded, d.pos + 1, 1)
                    LEFT JOIN base64 c2 ON d.pos <= length(d.encoded) AND c2.ch = substr(d.encoded, d.pos + 2, 1)
                    LEFT JOIN base64 c3 ON d.pos <= length(d.encoded) AND c3.ch = substr(d.encoded, d.pos + 3, 1)
                    WHERE d.done = 0
                )
                UPDATE ObjBuilding
                SET ElevatorHeightSequences = COALESCE((
                    SELECT s.out FROM decoded s WHERE s.row_id = ObjBuilding.rowid AND s.done = 1 LIMIT 1
                ), ElevatorHeightSequences)
                WHERE json_valid(ElevatorHeightSequences)
                  AND json_type(ElevatorHeightSequences) = 'array'
                  AND EXISTS (SELECT 1 FROM json_each(ObjBuilding.ElevatorHeightSequences) WHERE type = 'text');
                """);

            migrationBuilder.RenameColumn(
                name: "Buildings",
                table: "ObjIndustry",
                newName: "BuildingTypes");

            migrationBuilder.Sql(
                """
                UPDATE ObjIndustry
                SET AnimationSequences = (
                    SELECT json_group_array(
                        CASE
                            WHEN json_valid(slot.value) THEN
                                CASE
                                    WHEN json_type(slot.value) = 'array' THEN json_object('Frames', json(slot.value))
                                    WHEN json_type(slot.value) = 'object' THEN json(slot.value)
                                    ELSE slot.value
                                END
                            ELSE slot.value
                        END
                        ORDER BY slot.key)
                    FROM json_each(ObjIndustry.AnimationSequences) AS slot)
                WHERE json_valid(AnimationSequences)
                  AND json_type(AnimationSequences) = 'array'
                  AND NOT EXISTS (
                      SELECT 1 FROM json_each(ObjIndustry.AnimationSequences)
                      WHERE type = 'text');
                """);

            migrationBuilder.Sql(
                """
                UPDATE ObjIndustry
                SET BuildingComponents = json_set(
                        BuildingComponents,
                        '$.BuildingVariations',
                        (SELECT json_group_array(json_object('PartIndices', json(slot.value)) ORDER BY slot.key)
                         FROM json_each(json_extract(ObjIndustry.BuildingComponents, '$.BuildingVariations')) AS slot))
                WHERE json_valid(BuildingComponents)
                  AND json_type(BuildingComponents, '$.BuildingVariations') = 'array'
                  AND json_array_length(json_extract(BuildingComponents, '$.BuildingVariations')) > 0
                  AND json_type(json_extract(BuildingComponents, '$.BuildingVariations'), '$[0]') = 'array';
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Format",
                table: "ObjSound",
                newName: "SoundObjectData");

            migrationBuilder.Sql(
                """
                UPDATE ObjSound
                SET SoundObjectData = json_object(
                    'Var00', 1,
                    'Offset', 8,
                    'Length', length(PcmData),
                    'PcmHeader', json(CASE
                        WHEN json_valid(SoundObjectData) THEN SoundObjectData
                        ELSE '{}'
                    END));
                """);

            migrationBuilder.RenameColumn(
                name: "Loop",
                table: "ObjSound",
                newName: "ShouldLoop");

            migrationBuilder.AddColumn<uint>(
                name: "NumUnkStructs",
                table: "ObjSound",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1u);

            migrationBuilder.AddColumn<byte[]>(
                name: "UnkData",
                table: "ObjSound",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[16]);

            migrationBuilder.RenameColumn(
                name: "CargoSlots",
                table: "ObjVehicle",
                newName: "MaxCargo");

            migrationBuilder.AddColumn<string>(
                name: "CompatibleCargoCategories",
                table: "ObjVehicle",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.Sql(
                """
                UPDATE ObjVehicle
                SET CompatibleCargoCategories = (
                    SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.Categories'), '[]')) ORDER BY slot.key)
                    FROM json_each(ObjVehicle.MaxCargo) AS slot
                ),
                MaxCargo = (
                    SELECT json_group_array(json_extract(slot.value, '$.MaxCargo') ORDER BY slot.key)
                    FROM json_each(ObjVehicle.MaxCargo) AS slot
                )
                WHERE json_valid(ObjVehicle.MaxCargo) AND json_type(ObjVehicle.MaxCargo) = 'array';
                """);

            migrationBuilder.AddColumn<byte>(
                name: "NumCarComponents",
                table: "ObjVehicle",
                type: "INTEGER",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<byte>(
                name: "NumSimultaneousCargoTypes",
                table: "ObjVehicle",
                type: "INTEGER",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.Sql(
                """
                UPDATE ObjVehicle
                SET NumCarComponents = CASE
                        WHEN json_valid(CarComponents) THEN json_array_length(CarComponents)
                        ELSE 0
                    END,
                    NumSimultaneousCargoTypes = CASE
                        WHEN json_valid(MaxCargo) THEN json_array_length(MaxCargo)
                        ELSE 0
                    END;
                """);

            migrationBuilder.RenameColumn(
                name: "BuildingTypes",
                table: "ObjIndustry",
                newName: "Buildings");

            migrationBuilder.Sql(
                """
                UPDATE ObjIndustry
                SET AnimationSequences = (
                    SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.Frames'), '[]')) ORDER BY slot.key)
                    FROM json_each(ObjIndustry.AnimationSequences) AS slot)
                WHERE json_valid(AnimationSequences) AND json_type(AnimationSequences) = 'array';
                """);

            migrationBuilder.Sql(
                """
                UPDATE ObjIndustry
                SET BuildingComponents = json_set(
                        BuildingComponents,
                        '$.BuildingVariations',
                        (SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.PartIndices'), '[]')) ORDER BY slot.key)
                         FROM json_each(json_extract(ObjIndustry.BuildingComponents, '$.BuildingVariations')) AS slot))
                WHERE json_valid(BuildingComponents)
                  AND json_type(BuildingComponents, '$.BuildingVariations') = 'array'
                  AND json_array_length(json_extract(BuildingComponents, '$.BuildingVariations')) > 0
                  AND json_type(json_extract(BuildingComponents, '$.BuildingVariations'), '$[0]') = 'object';
                """);

            migrationBuilder.AddColumn<string>(
                name: "ConsumedCargoQuantity",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ConsumedCargoType",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ProducedCargoQuantity",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ProducedCargoType",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ProducedQuantity",
                table: "ObjBuilding",
                type: "json",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.Sql(
                """
                UPDATE ObjBuilding
                SET ProducedQuantity = json_array(
                        COALESCE(json_extract(ProducedCargo, '$[0].ProductionThreshold'), 0),
                        COALESCE(json_extract(ProducedCargo, '$[1].ProductionThreshold'), 0)),
                    ProducedCargoType = COALESCE((
                        SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.Cargo'), '{}')) ORDER BY slot.key)
                        FROM json_each(ObjBuilding.ProducedCargo) AS slot), '[]'),
                    ProducedCargoQuantity = json_array(
                        COALESCE(json_extract(ProducedCargo, '$[0].Quantity'), 0),
                        COALESCE(json_extract(ProducedCargo, '$[1].Quantity'), 0)),
                    ConsumedCargoType = COALESCE((
                        SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.Cargo'), '{}')) ORDER BY slot.key)
                        FROM json_each(ObjBuilding.ConsumedCargo) AS slot), '[]'),
                    ConsumedCargoQuantity = json_array(
                        COALESCE(json_extract(ConsumedCargo, '$[0].Quantity'), 0),
                        COALESCE(json_extract(ConsumedCargo, '$[1].Quantity'), 0))
                WHERE json_valid(ProducedCargo) AND json_valid(ConsumedCargo);
                """);

            migrationBuilder.DropColumn(
                name: "ProducedCargo",
                table: "ObjBuilding");

            migrationBuilder.DropColumn(
                name: "ConsumedCargo",
                table: "ObjBuilding");

            // Convert each { "Heights": [...] } back into the legacy base64 byte-array string representation.
            migrationBuilder.Sql(
                """
                WITH RECURSIVE
                b64(bits, ch) AS (
                    VALUES (0, 'A'), (1, 'B'), (2, 'C'), (3, 'D'), (4, 'E'), (5, 'F'), (6, 'G'), (7, 'H'),
                           (8, 'I'), (9, 'J'), (10, 'K'), (11, 'L'), (12, 'M'), (13, 'N'), (14, 'O'), (15, 'P'),
                           (16, 'Q'), (17, 'R'), (18, 'S'), (19, 'T'), (20, 'U'), (21, 'V'), (22, 'W'), (23, 'X'),
                           (24, 'Y'), (25, 'Z'), (26, 'a'), (27, 'b'), (28, 'c'), (29, 'd'), (30, 'e'), (31, 'f'),
                           (32, 'g'), (33, 'h'), (34, 'i'), (35, 'j'), (36, 'k'), (37, 'l'), (38, 'm'), (39, 'n'),
                           (40, 'o'), (41, 'p'), (42, 'q'), (43, 'r'), (44, 's'), (45, 't'), (46, 'u'), (47, 'v'),
                           (48, 'w'), (49, 'x'), (50, 'y'), (51, 'z'), (52, '0'), (53, '1'), (54, '2'), (55, '3'),
                           (56, '4'), (57, '5'), (58, '6'), (59, '7'), (60, '8'), (61, '9'), (62, '+'), (63, '/')
                ),
                encoded_state(row_id, source, element_index, element_count, out, bytes, len, byte_index, item, done) AS (
                    SELECT b.rowid, b.ElevatorHeightSequences, 0, json_array_length(b.ElevatorHeightSequences), '[',
                           COALESCE(json_extract(b.ElevatorHeightSequences, '$[0].Heights'), '[]'),
                           COALESCE(json_array_length(json_extract(b.ElevatorHeightSequences, '$[0].Heights')), 0),
                           0, '',
                           CASE WHEN json_array_length(b.ElevatorHeightSequences) = 0 THEN 1 ELSE 0 END
                    FROM ObjBuilding b
                    WHERE json_valid(b.ElevatorHeightSequences)
                      AND json_type(b.ElevatorHeightSequences) = 'array'
                      AND EXISTS (SELECT 1 FROM json_each(b.ElevatorHeightSequences) WHERE type = 'object')
                    UNION ALL
                    SELECT d.row_id,
                           d.source,
                           d.element_index + CASE WHEN d.byte_index < d.len THEN 0 ELSE 1 END,
                           d.element_count,
                           CASE WHEN d.byte_index < d.len THEN d.out
                                ELSE d.out
                                     || CASE WHEN d.element_index > 0 THEN ',' ELSE '' END
                                     || '"' || d.item || '"'
                                     || CASE WHEN d.element_index + 1 >= d.element_count THEN ']' ELSE '' END
                           END,
                           CASE WHEN d.byte_index < d.len THEN d.bytes
                                WHEN d.element_index + 1 < d.element_count
                                     THEN COALESCE(json_extract(d.source, '$[' || (d.element_index + 1) || '].Heights'), '[]')
                                ELSE '[]'
                           END,
                           CASE WHEN d.byte_index < d.len THEN d.len
                                WHEN d.element_index + 1 < d.element_count
                                     THEN COALESCE(json_array_length(json_extract(d.source, '$[' || (d.element_index + 1) || '].Heights')), 0)
                                ELSE 0
                           END,
                           CASE WHEN d.byte_index < d.len THEN d.byte_index + 3 ELSE 0 END,
                           CASE WHEN d.byte_index < d.len THEN d.item
                                     || COALESCE(c0.ch, 'A')
                                     || COALESCE(c1.ch, 'A')
                                     || CASE WHEN d.byte_index + 1 < d.len THEN COALESCE(c2.ch, 'A') ELSE '=' END
                                     || CASE WHEN d.byte_index + 2 < d.len THEN COALESCE(c3.ch, 'A') ELSE '=' END
                                ELSE ''
                           END,
                           CASE WHEN d.byte_index < d.len THEN 0
                                WHEN d.element_index + 1 >= d.element_count THEN 1
                                ELSE 0
                           END
                    FROM encoded_state d
                    LEFT JOIN b64 c0 ON d.byte_index < d.len
                        AND c0.bits = (COALESCE(json_extract(d.bytes, '$[' || d.byte_index || ']'), 0) >> 2)
                    LEFT JOIN b64 c1 ON d.byte_index < d.len
                        AND c1.bits = (((COALESCE(json_extract(d.bytes, '$[' || d.byte_index || ']'), 0) & 3) << 4)
                            | (COALESCE(json_extract(d.bytes, '$[' || (d.byte_index + 1) || ']'), 0) >> 4))
                    LEFT JOIN b64 c2 ON d.byte_index < d.len
                        AND c2.bits = (((COALESCE(json_extract(d.bytes, '$[' || (d.byte_index + 1) || ']'), 0) & 15) << 2)
                            | (COALESCE(json_extract(d.bytes, '$[' || (d.byte_index + 2) || ']'), 0) >> 6))
                    LEFT JOIN b64 c3 ON d.byte_index < d.len
                        AND c3.bits = (COALESCE(json_extract(d.bytes, '$[' || (d.byte_index + 2) || ']'), 0) & 63)
                    WHERE d.done = 0
                )
                UPDATE ObjBuilding
                SET ElevatorHeightSequences = COALESCE((
                    SELECT s.out FROM encoded_state s WHERE s.row_id = ObjBuilding.rowid AND s.done = 1 LIMIT 1
                ), ElevatorHeightSequences)
                WHERE json_valid(ElevatorHeightSequences)
                  AND json_type(ElevatorHeightSequences) = 'array'
                  AND EXISTS (SELECT 1 FROM json_each(ObjBuilding.ElevatorHeightSequences) WHERE type = 'object');
                """);

            migrationBuilder.Sql(
                """
                UPDATE ObjBuilding
                SET BuildingComponents = json_set(
                        BuildingComponents,
                        '$.BuildingVariations',
                        (SELECT json_group_array(json(COALESCE(json_extract(slot.value, '$.PartIndices'), '[]')) ORDER BY slot.key)
                         FROM json_each(json_extract(ObjBuilding.BuildingComponents, '$.BuildingVariations')) AS slot))
                WHERE json_valid(BuildingComponents)
                  AND json_type(BuildingComponents, '$.BuildingVariations') = 'array'
                  AND json_array_length(json_extract(BuildingComponents, '$.BuildingVariations')) > 0
                  AND json_type(json_extract(BuildingComponents, '$.BuildingVariations'), '$[0]') = 'object';
                """);

        }
    }
}
