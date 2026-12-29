using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using MessagePack;

namespace KKAutoFit
{
    // Read-only fallback for cards whose author set the shoe pose in BSS.
    // Toe is the combined pitch, Z is the foot's local position offset in metres.
    internal struct CardFootPose
    {
        internal float Angle, Toe, Z, ScaleZ;

        // The Stiletto 1.3 scene driver only applies rotations and height.
        // Keep the geometric fit when it cannot reproduce the entire card pose.
        internal bool CanApply
        {
            get
            {
                return Stiletto13.Native || (GameContext.Maker && FitPlugin.Stand.Value) ||
                       (Math.Abs(Z)<=.00001f && Math.Abs(ScaleZ-1f)<=.00001f);
            }
        }

        // Bind only the read API. No save callbacks, no assembly reference,
        // and no work on the ordinary shoe path when Extended Save is absent.
        static MethodInfo cardData,coordinateData;
        static FieldInfo versionField,dataField;
        internal static void Init()
        {
            cardData=coordinateData=null;
            try
            {
                var api=GameContext.PluginType("com.bepis.bepinex.extendedsave","ExtensibleSaveFormat.ExtendedSave");
                if(api==null) return;
                var card=api.GetMethod("GetExtendedDataById",new Type[]{typeof(ChaFile),typeof(string)});
                var coord=api.GetMethod("GetExtendedDataById",new Type[]{typeof(ChaFileCoordinate),typeof(string)});
                if(card==null || !card.IsStatic) return;
                versionField=card.ReturnType.GetField("version");
                dataField=card.ReturnType.GetField("data");
                if(versionField==null || versionField.FieldType!=typeof(int) || dataField==null) return;
                cardData=card;
                if(coord!=null && coord.IsStatic && coord.ReturnType==card.ReturnType) coordinateData=coord;
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        static byte[] PoseBytes(MethodInfo read,object source)
        {
            if(read==null || source==null) return null;
            var block=read.Invoke(null,new object[]{source,"BonerStateSync"});
            if(block==null || (int)versionField.GetValue(block)!=1) return null;
            var fields=dataField.GetValue(block) as IDictionary<string,object>;
            object value;
            return fields!=null && fields.TryGetValue("BonerPropertyList",out value) ? value as byte[] : null;
        }

        internal static bool TryRead(ChaControl c, int slot, out CardFootPose result)
        {
            result = new CardFootPose();
            if (cardData==null || !c || c.fileStatus == null || c.chaFile == null || (slot != 7 && slot != 8)) return false;
            if (Chainloader.PluginInfos.ContainsKey("BonerStateSync") ||
                Chainloader.PluginInfos.ContainsKey("madevil.kk.BonerStateSync")) return false;
            int index = c.fileStatus.coordinateType;
            var outfits = c.chaFile.coordinate;
            if (outfits == null || index < 0 || index >= outfits.Length) return false;
            try
            {
                // LoadFileLimited copies the clothing fields but leaves some
                // extended blocks on KKAPI's source card. Prefer LastLoadedChaFile
                // when it matches the wearer and saved shoe, otherwise fall back
                // to c.chaFile and finally the loaded coordinate card.
                int saved = ShoeId(outfits[index], slot);
                int worn = ShoeId(c.nowCoordinate, slot);
                if (worn <= 0) return false;
                if (saved == worn)
                {
                    var last = GameContext.LastCard(c);
                    if (last != null && last != c.chaFile &&
                        last.parameter != null && c.chaFile.parameter != null &&
                        last.parameter.fullname == c.chaFile.parameter.fullname &&
                        last.coordinate != null && index < last.coordinate.Length &&
                        ShoeId(last.coordinate[index], slot) == saved &&
                        TryParse(PoseBytes(cardData,last), index, slot, out result))
                        return true;
                    if (TryParse(PoseBytes(cardData,c.chaFile), index, slot, out result))
                        return true;
                }
                var bytes = PoseBytes(coordinateData,c.nowCoordinate);
                return TryParse(bytes, index, slot, out result) ||
                       (index != 0 && TryParse(bytes, 0, slot, out result));
            }
            catch (Exception) { return false; }
        }

        static int ShoeId(ChaFileCoordinate outfit, int slot)
        {
            if (outfit == null || outfit.clothes == null) return -1;
            var parts = outfit.clothes.parts;
            return parts != null && slot < parts.Length && parts[slot] != null ? parts[slot].id : -1;
        }

        internal static bool TryParse(byte[] bytes, int coordinate, int slot, out CardFootPose result)
        {
            result = new CardFootPose();
            if (bytes == null || bytes.Length < 4 || bytes.Length > 256 * 1024 ||
                coordinate < 0 || (slot != 7 && slot != 8)) return false;
            try
            {
                Reader reader = new Reader(bytes);
                int count = reader.ArraySize();
                if (count < 4 || count > 2048) return false;
                Joint[] joints = new Joint[4];
                int seen = 0;
                for (int i = 0; i < count; ++i)
                {
                    Entry row = reader.ReadEntry();
                    if (row.Coordinate != coordinate || row.Slot != slot || row.State != 0 || row.Priority != 0) continue;
                    int bone;
                    switch (row.Name)
                    {
                        case "cf_j_foot_L": bone = 0; break;
                        case "cf_j_foot_R": bone = 1; break;
                        case "cf_j_toes_L": bone = 2; break;
                        case "cf_j_toes_R": bone = 3; break;
                        default: continue;
                    }
                    if ((seen & (1 << bone)) != 0 || !row.Modifier.Valid(bone < 2)) return false;
                    seen |= 1 << bone;
                    joints[bone] = row.Modifier;
                }
                if (!reader.Finished || seen != 15 || !joints[0].Matches(joints[1]) ||
                    !joints[2].Matches(joints[3])) return false;
                float toe = joints[0].Pitch + joints[2].Pitch;
                if (toe < -12 || toe > 22) return false;
                result = new CardFootPose {
                    Angle = joints[0].Pitch, Toe = toe, Z = joints[0].Z, ScaleZ = joints[0].ScaleZ
                };
                return true;
            }
            catch (Exception) { return false; }
        }

        struct Entry
        {
            internal int Coordinate, Slot, State, Priority;
            internal string Name;
            internal Joint Modifier;
        }

        struct Joint
        {
            internal float Pitch, Z, ScaleZ;
            internal bool OtherAxesNeutral;
            internal bool Valid(bool foot)
            {
                if (!OtherAxesNeutral) return false;
                if (foot) return Pitch >= 0 && Pitch <= 70 && Math.Abs(Z) <= .04f && ScaleZ >= .8f && ScaleZ <= 1.3f;
                return Pitch >= -80 && Pitch <= 12 && Math.Abs(Z) <= .00001f && Math.Abs(ScaleZ - 1) <= .00001f;
            }
            internal bool Matches(Joint b)
            {
                return Math.Abs(Pitch - b.Pitch) <= .001f && Math.Abs(Z - b.Z) <= .00001f &&
                    Math.Abs(ScaleZ - b.ScaleZ) <= .00001f;
            }
        }

        // Fixed-depth v1 schema. Read only individual primitive values and
        // bounded strings. No object deserializer or recursive extension reads.
        struct Reader
        {
            readonly byte[] data;
            int pos;
            internal Reader(byte[] data) { this.data = data; pos = 0; }
            internal bool Finished { get { return pos == data.Length; } }

            internal int ArraySize()
            {
                int n;
                int value = MessagePackBinary.ReadArrayHeader(data, pos, out n);
                pos += n;
                return value;
            }
            int Integer()
            {
                int n;
                int value = MessagePackBinary.ReadInt32(data, pos, out n);
                pos += n;
                return value;
            }
            float Number()
            {
                if (data[pos] != 0xca && data[pos] != 0xcb) return Integer();
                int n;
                float value = (float)MessagePackBinary.ReadDouble(data, pos, out n);
                pos += n;
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new FormatException();
                return value;
            }
            string Text()
            {
                int tag = data[pos];
                if (!(tag >= 0xa0 && tag <= 0xbf) && !(tag == 0xd9 && data[pos + 1] <= 128))
                    throw new FormatException();
                int n;
                string value = MessagePackBinary.ReadString(data, pos, out n);
                pos += n;
                return value;
            }
            internal Entry ReadEntry()
            {
                int n;
                if (MessagePackBinary.ReadMapHeader(data, pos, out n) != 6) throw new FormatException();
                pos += n;
                int fields = 0;
                Entry row = new Entry();
                for (int i = 0; i < 6; ++i)
                {
                    switch (Text())
                    {
                        case "Coordinate": row.Coordinate = Integer(); fields |= 1; break;
                        case "Slot": row.Slot = Integer(); fields |= 2; break;
                        case "State": row.State = Integer(); fields |= 4; break;
                        case "Name": row.Name = Text(); fields |= 8; break;
                        case "Modifier": row.Modifier = ReadJoint(); fields |= 16; break;
                        case "Priority": row.Priority = Integer(); fields |= 32; break;
                        default: throw new FormatException();
                    }
                }
                if (fields != 63) throw new FormatException();
                return row;
            }
            Joint ReadJoint()
            {
                // ABMX layout: [scale XYZ, length, offset XYZ, tilt XYZ].
                if (ArraySize() != 4 || ArraySize() != 3) throw new FormatException();
                float sx = Number(), sy = Number(), sz = Number(), length = Number();
                if (ArraySize() != 3) throw new FormatException();
                float x = Number(), y = Number(), z = Number();
                if (ArraySize() != 3) throw new FormatException();
                float pitch = Number(), yaw = Number(), roll = Number();
                return new Joint {
                    Pitch = pitch, Z = z, ScaleZ = sz,
                    OtherAxesNeutral = Math.Abs(sx - 1) <= .00001f && Math.Abs(sy - 1) <= .00001f &&
                        Math.Abs(length - 1) <= .00001f && Math.Abs(x) <= .00001f && Math.Abs(y) <= .00001f &&
                        Math.Abs(yaw) <= .001f && Math.Abs(roll) <= .001f
                };
            }
        }
    }
}
