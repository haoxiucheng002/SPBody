#region Designer generated code
#nullable disable
#pragma warning disable IDE0044, IDE0300, IDE0090, IDE1006, IDE0031, IDE0041
using Pb = global::Google.Protobuf;
//using Pbc = global::Google.Protobuf.Collections;
using Pbr = global::Google.Protobuf.Reflection;
//using Scg = global::System.Collections.Generic;

namespace SPBody.Helpers
{
    /// <summary>Holder for reflection information generated from session.proto</summary>
    public static partial class SessionReflection
    {

        #region Descriptor
        /// <summary>File descriptor for session.proto</summary>
        public static Pbr::FileDescriptor Descriptor
        {
            get { return descriptor; }
        }
        private static Pbr::FileDescriptor descriptor;

        static SessionReflection()
        {
            byte[] descriptorData = global::System.Convert.FromBase64String(
                string.Concat(
                  "Cg1zZXNzaW9uLnByb3RvEg1wd2RfZ2VuZXJhdGVyGh9nb29nbGUvcHJvdG9i",
                  "dWYvdGltZXN0YW1wLnByb3RvGh5nb29nbGUvcHJvdG9idWYvZHVyYXRpb24u",
                  "cHJvdG8iSQoMc2Vzc2lvbl90eXJ6Eg4KBnR5cnpwahgBIAEoCRIpCgVzeHNq",
                  "YxgCIAEoCzIaLmdvb2dsZS5wcm90b2J1Zi5UaW1lc3RhbXAipAEKB3Nlc3Np",
                  "b24SDAoEa2hiehgBIAEoCRIMCgRqeW1tGAIgASgJEikKBXFzc2pjGAMgASgL",
                  "MhouZ29vZ2xlLnByb3RvYnVmLlRpbWVzdGFtcBInCgR5eHNqGAQgASgLMhku",
                  "Z29vZ2xlLnByb3RvYnVmLkR1cmF0aW9uEikKBHR5cnoYBSABKAsyGy5wd2Rf",
                  "Z2VuZXJhdGVyLnNlc3Npb25fdHlyekID+AEBUABQAWIGcHJvdG8z"));
            descriptor = Pbr::FileDescriptor.FromGeneratedCode(descriptorData,
                new Pbr::FileDescriptor[] { global::Google.Protobuf.WellKnownTypes.TimestampReflection.Descriptor, global::Google.Protobuf.WellKnownTypes.DurationReflection.Descriptor, },
                new Pbr::GeneratedClrTypeInfo(null, null, new Pbr::GeneratedClrTypeInfo[] {
            new Pbr::GeneratedClrTypeInfo(typeof(global::SPBody.Helpers.session_tyrz), global::SPBody.Helpers.session_tyrz.Parser, new[]{ "tyrzpj", "sxsjc" }, null, null, null, null),
            new Pbr::GeneratedClrTypeInfo(typeof(global::SPBody.Helpers.Session), global::SPBody.Helpers.Session.Parser, new[]{ "khbz", "jymm", "qssjc", "yxsj", "tyrz" }, null, null, null, null)
                }));
        }
        #endregion

    }
    #region Messages
    public sealed partial class session_tyrz : Pb::IMessage<session_tyrz>
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
      , Pb::IBufferMessage
#endif
    {
        private static readonly Pb::MessageParser<session_tyrz> _parser = new Pb::MessageParser<session_tyrz>(() => new session_tyrz());
        private Pb::UnknownFieldSet _unknownFields;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public static Pb::MessageParser<session_tyrz> Parser { get { return _parser; } }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public static Pbr::MessageDescriptor Descriptor
        {
            get { return global::SPBody.Helpers.SessionReflection.Descriptor.MessageTypes[0]; }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        Pbr::MessageDescriptor Pb::IMessage.Descriptor
        {
            get { return Descriptor; }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public session_tyrz()
        {
            OnConstruction();
        }

        partial void OnConstruction();

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public session_tyrz(session_tyrz other) : this()
        {
            tyrzpj_ = other.tyrzpj_;
            sxsjc_ = other.sxsjc_ != null ? other.sxsjc_.Clone() : null;
            _unknownFields = Pb::UnknownFieldSet.Clone(other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public session_tyrz Clone()
        {
            return new session_tyrz(this);
        }

        /// <summary>Field number for the "tyrzpj" field.</summary>
        public const int TyrzpjFieldNumber = 1;
        private string tyrzpj_ = "";
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public string tyrzpj
        {
            get { return tyrzpj_; }
            set
            {
                tyrzpj_ = Pb::ProtoPreconditions.CheckNotNull(value, "value");
            }
        }

        /// <summary>Field number for the "sxsjc" field.</summary>
        public const int SxsjcFieldNumber = 2;
        private global::Google.Protobuf.WellKnownTypes.Timestamp sxsjc_;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public global::Google.Protobuf.WellKnownTypes.Timestamp sxsjc
        {
            get { return sxsjc_; }
            set
            {
                sxsjc_ = value;
            }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override bool Equals(object other)
        {
            return Equals(other as session_tyrz);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public bool Equals(session_tyrz other)
        {
            if (ReferenceEquals(other, null))
            {
                return false;
            }
            if (ReferenceEquals(other, this))
            {
                return true;
            }
            if (tyrzpj != other.tyrzpj) return false;
            if (!object.Equals(sxsjc, other.sxsjc)) return false;
            return Equals(_unknownFields, other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override int GetHashCode()
        {
            int hash = 1;
            if (tyrzpj.Length != 0) hash ^= tyrzpj.GetHashCode();
            if (sxsjc_ != null) hash ^= sxsjc.GetHashCode();
            if (_unknownFields != null)
            {
                hash ^= _unknownFields.GetHashCode();
            }
            return hash;
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override string ToString()
        {
            return Pb::JsonFormatter.ToDiagnosticString(this);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void WriteTo(Pb::CodedOutputStream output)
        {
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
            output.WriteRawMessage(this);
#else
      if (Tyrzpj.Length != 0) {
        output.WriteRawTag(10);
        output.WriteString(Tyrzpj);
      }
      if (sxsjc_ != null) {
        output.WriteRawTag(18);
        output.WriteMessage(Sxsjc);
      }
      if (_unknownFields != null) {
        _unknownFields.WriteTo(output);
      }
#endif
        }

#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        void Pb::IBufferMessage.InternalWriteTo(ref Pb::WriteContext output)
        {
            if (tyrzpj.Length != 0)
            {
                output.WriteRawTag(10);
                output.WriteString(tyrzpj);
            }
            if (sxsjc_ != null)
            {
                output.WriteRawTag(18);
                output.WriteMessage(sxsjc);
            }
            if (_unknownFields != null)
            {
                _unknownFields.WriteTo(ref output);
            }
        }
#endif

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public int CalculateSize()
        {
            int size = 0;
            if (tyrzpj.Length != 0)
            {
                size += 1 + Pb::CodedOutputStream.ComputeStringSize(tyrzpj);
            }
            if (sxsjc_ != null)
            {
                size += 1 + Pb::CodedOutputStream.ComputeMessageSize(sxsjc);
            }
            if (_unknownFields != null)
            {
                size += _unknownFields.CalculateSize();
            }
            return size;
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void MergeFrom(session_tyrz other)
        {
            if (other == null)
            {
                return;
            }
            if (other.tyrzpj.Length != 0)
            {
                tyrzpj = other.tyrzpj;
            }
            if (other.sxsjc_ != null)
            {
                if (sxsjc_ == null)
                {
                    sxsjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
                }
                sxsjc.MergeFrom(other.sxsjc);
            }
            _unknownFields = Pb::UnknownFieldSet.MergeFrom(_unknownFields, other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void MergeFrom(Pb::CodedInputStream input)
        {
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
            input.ReadRawMessage(this);
#else
      uint tag;
      while ((tag = input.ReadTag()) != 0) {
        switch(tag) {
          default:
            _unknownFields = pb::UnknownFieldSet.MergeFieldFrom(_unknownFields, input);
            break;
          case 10: {
            Tyrzpj = input.ReadString();
            break;
          }
          case 18: {
            if (sxsjc_ == null) {
              Sxsjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
            }
            input.ReadMessage(Sxsjc);
            break;
          }
        }
      }
#endif
        }

#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        void Pb::IBufferMessage.InternalMergeFrom(ref Pb::ParseContext input)
        {
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    default:
                        _unknownFields = Pb::UnknownFieldSet.MergeFieldFrom(_unknownFields, ref input);
                        break;
                    case 10:
                        {
                            tyrzpj = input.ReadString();
                            break;
                        }
                    case 18:
                        {
                            if (sxsjc_ == null)
                            {
                                sxsjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
                            }
                            input.ReadMessage(sxsjc);
                            break;
                        }
                }
            }
        }
#endif

    }

    public sealed partial class Session : Pb::IMessage<Session>
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
      , Pb::IBufferMessage
#endif
    {
        private static readonly Pb::MessageParser<Session> _parser = new Pb::MessageParser<Session>(() => new Session());
        private Pb::UnknownFieldSet _unknownFields;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public static Pb::MessageParser<Session> Parser { get { return _parser; } }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public static Pbr::MessageDescriptor Descriptor
        {
            get { return global::SPBody.Helpers.SessionReflection.Descriptor.MessageTypes[1]; }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        Pbr::MessageDescriptor Pb::IMessage.Descriptor
        {
            get { return Descriptor; }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public Session()
        {
            OnConstruction();
        }

        partial void OnConstruction();

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public Session(Session other) : this()
        {
            khbz_ = other.khbz_;
            jymm_ = other.jymm_;
            qssjc_ = other.qssjc_ != null ? other.qssjc_.Clone() : null;
            yxsj_ = other.yxsj_ != null ? other.yxsj_.Clone() : null;
            tyrz_ = other.tyrz_ != null ? other.tyrz_.Clone() : null;
            _unknownFields = Pb::UnknownFieldSet.Clone(other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public Session Clone()
        {
            return new Session(this);
        }

        /// <summary>Field number for the "khbz" field.</summary>
        public const int KhbzFieldNumber = 1;
        private string khbz_ = "";
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public string khbz
        {
            get { return khbz_; }
            set
            {
                khbz_ = Pb::ProtoPreconditions.CheckNotNull(value, "value");
            }
        }

        /// <summary>Field number for the "jymm" field.</summary>
        public const int JymmFieldNumber = 2;
        private string jymm_ = "";
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public string jymm
        {
            get { return jymm_; }
            set
            {
                jymm_ = Pb::ProtoPreconditions.CheckNotNull(value, "value");
            }
        }

        /// <summary>Field number for the "qssjc" field.</summary>
        public const int QssjcFieldNumber = 3;
        private global::Google.Protobuf.WellKnownTypes.Timestamp qssjc_;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public global::Google.Protobuf.WellKnownTypes.Timestamp qssjc
        {
            get { return qssjc_; }
            set
            {
                qssjc_ = value;
            }
        }

        /// <summary>Field number for the "yxsj" field.</summary>
        public const int YxsjFieldNumber = 4;
        private global::Google.Protobuf.WellKnownTypes.Duration yxsj_;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public global::Google.Protobuf.WellKnownTypes.Duration yxsj
        {
            get { return yxsj_; }
            set
            {
                yxsj_ = value;
            }
        }

        /// <summary>Field number for the "tyrz" field.</summary>
        public const int TyrzFieldNumber = 5;
        private global::SPBody.Helpers.session_tyrz tyrz_;
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public global::SPBody.Helpers.session_tyrz tyrz
        {
            get { return tyrz_; }
            set
            {
                tyrz_ = value;
            }
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override bool Equals(object other)
        {
            return Equals(other as Session);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public bool Equals(Session other)
        {
            if (ReferenceEquals(other, null))
            {
                return false;
            }
            if (ReferenceEquals(other, this))
            {
                return true;
            }
            if (khbz != other.khbz) return false;
            if (jymm != other.jymm) return false;
            if (!object.Equals(qssjc, other.qssjc)) return false;
            if (!object.Equals(yxsj, other.yxsj)) return false;
            if (!object.Equals(tyrz, other.tyrz)) return false;
            return Equals(_unknownFields, other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override int GetHashCode()
        {
            int hash = 1;
            if (khbz.Length != 0) hash ^= khbz.GetHashCode();
            if (jymm.Length != 0) hash ^= jymm.GetHashCode();
            if (qssjc_ != null) hash ^= qssjc.GetHashCode();
            if (yxsj_ != null) hash ^= yxsj.GetHashCode();
            if (tyrz_ != null) hash ^= tyrz.GetHashCode();
            if (_unknownFields != null)
            {
                hash ^= _unknownFields.GetHashCode();
            }
            return hash;
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public override string ToString()
        {
            return Pb::JsonFormatter.ToDiagnosticString(this);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void WriteTo(Pb::CodedOutputStream output)
        {
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
            output.WriteRawMessage(this);
#else
      if (Khbz.Length != 0) {
        output.WriteRawTag(10);
        output.WriteString(Khbz);
      }
      if (Jymm.Length != 0) {
        output.WriteRawTag(18);
        output.WriteString(Jymm);
      }
      if (qssjc_ != null) {
        output.WriteRawTag(26);
        output.WriteMessage(Qssjc);
      }
      if (yxsj_ != null) {
        output.WriteRawTag(34);
        output.WriteMessage(Yxsj);
      }
      if (tyrz_ != null) {
        output.WriteRawTag(42);
        output.WriteMessage(Tyrz);
      }
      if (_unknownFields != null) {
        _unknownFields.WriteTo(output);
      }
#endif
        }

#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        void Pb::IBufferMessage.InternalWriteTo(ref Pb::WriteContext output)
        {
            if (khbz.Length != 0)
            {
                output.WriteRawTag(10);
                output.WriteString(khbz);
            }
            if (jymm.Length != 0)
            {
                output.WriteRawTag(18);
                output.WriteString(jymm);
            }
            if (qssjc_ != null)
            {
                output.WriteRawTag(26);
                output.WriteMessage(qssjc);
            }
            if (yxsj_ != null)
            {
                output.WriteRawTag(34);
                output.WriteMessage(yxsj);
            }
            if (tyrz_ != null)
            {
                output.WriteRawTag(42);
                output.WriteMessage(tyrz);
            }
            if (_unknownFields != null)
            {
                _unknownFields.WriteTo(ref output);
            }
        }
#endif

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public int CalculateSize()
        {
            int size = 0;
            if (khbz.Length != 0)
            {
                size += 1 + Pb::CodedOutputStream.ComputeStringSize(khbz);
            }
            if (jymm.Length != 0)
            {
                size += 1 + Pb::CodedOutputStream.ComputeStringSize(jymm);
            }
            if (qssjc_ != null)
            {
                size += 1 + Pb::CodedOutputStream.ComputeMessageSize(qssjc);
            }
            if (yxsj_ != null)
            {
                size += 1 + Pb::CodedOutputStream.ComputeMessageSize(yxsj);
            }
            if (tyrz_ != null)
            {
                size += 1 + Pb::CodedOutputStream.ComputeMessageSize(tyrz);
            }
            if (_unknownFields != null)
            {
                size += _unknownFields.CalculateSize();
            }
            return size;
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void MergeFrom(Session other)
        {
            if (other == null)
            {
                return;
            }
            if (other.khbz.Length != 0)
            {
                khbz = other.khbz;
            }
            if (other.jymm.Length != 0)
            {
                jymm = other.jymm;
            }
            if (other.qssjc_ != null)
            {
                if (qssjc_ == null)
                {
                    qssjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
                }
                qssjc.MergeFrom(other.qssjc);
            }
            if (other.yxsj_ != null)
            {
                if (yxsj_ == null)
                {
                    yxsj = new global::Google.Protobuf.WellKnownTypes.Duration();
                }
                yxsj.MergeFrom(other.yxsj);
            }
            if (other.tyrz_ != null)
            {
                if (tyrz_ == null)
                {
                    tyrz = new global::SPBody.Helpers.session_tyrz();
                }
                tyrz.MergeFrom(other.tyrz);
            }
            _unknownFields = Pb::UnknownFieldSet.MergeFrom(_unknownFields, other._unknownFields);
        }

        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        public void MergeFrom(Pb::CodedInputStream input)
        {
#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
            input.ReadRawMessage(this);
#else
      uint tag;
      while ((tag = input.ReadTag()) != 0) {
        switch(tag) {
          default:
            _unknownFields = pb::UnknownFieldSet.MergeFieldFrom(_unknownFields, input);
            break;
          case 10: {
            Khbz = input.ReadString();
            break;
          }
          case 18: {
            Jymm = input.ReadString();
            break;
          }
          case 26: {
            if (qssjc_ == null) {
              Qssjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
            }
            input.ReadMessage(Qssjc);
            break;
          }
          case 34: {
            if (yxsj_ == null) {
              Yxsj = new global::Google.Protobuf.WellKnownTypes.Duration();
            }
            input.ReadMessage(Yxsj);
            break;
          }
          case 42: {
            if (tyrz_ == null) {
              Tyrz = new global::BodyEnctyption.session_tyrz();
            }
            input.ReadMessage(Tyrz);
            break;
          }
        }
      }
#endif
        }

#if !GOOGLE_PROTOBUF_REFSTRUCT_COMPATIBILITY_MODE
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute]
        void Pb::IBufferMessage.InternalMergeFrom(ref Pb::ParseContext input)
        {
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    default:
                        _unknownFields = Pb::UnknownFieldSet.MergeFieldFrom(_unknownFields, ref input);
                        break;
                    case 10:
                        {
                            khbz = input.ReadString();
                            break;
                        }
                    case 18:
                        {
                            jymm = input.ReadString();
                            break;
                        }
                    case 26:
                        {
                            if (qssjc_ == null)
                            {
                                qssjc = new global::Google.Protobuf.WellKnownTypes.Timestamp();
                            }
                            input.ReadMessage(qssjc);
                            break;
                        }
                    case 34:
                        {
                            if (yxsj_ == null)
                            {
                                yxsj = new global::Google.Protobuf.WellKnownTypes.Duration();
                            }
                            input.ReadMessage(yxsj);
                            break;
                        }
                    case 42:
                        {
                            if (tyrz_ == null)
                            {
                                tyrz = new global::SPBody.Helpers.session_tyrz();
                            }
                            input.ReadMessage(tyrz);
                            break;
                        }
                }
            }
        }
#endif

    }

    #endregion

}

#endregion Designer generated code