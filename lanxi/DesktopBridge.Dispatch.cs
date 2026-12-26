using System;
using System.Collections;
using System.Reflection;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed partial class DesktopBridge
    {
        internal bool SendUserToMainChat(object form, string text, out string error, Action<string> log = null)
        {
            error = "";
            pendingPetReply = null;
            pendingPetRound = null;
            string replaces = replacedPetRound;
            replacedPetRound = null;
            string txt = (text ?? "").Trim();
            if (txt.Length == 0) { error = "消息不能为空"; return false; }
            if (bridgeHost != null)
            {
                if (stopped) { error = "主窗口已关闭"; return false; }
                object uHandle, rHandle;
                string rRound;
                bool sent = bridgeHost.SendPetUserMessage(txt, replaces, out uHandle, out rHandle, out rRound, out error);
                if (uHandle != null)
                {
                    tracked[uHandle] = new MsgTrack
                    {
                        LastText = txt,
                        ChangedAt = DateTime.UtcNow,
                        DeliveredText = true,
                        DeliveredAudio = true,
                        SelfSent = true
                    };
                    lastUserTurnAt = DateTime.UtcNow;
                }
                pendingPetReply = rHandle;
                pendingPetRound = rRound;
                return sent;
            }
            if (form == null) { error = "未找到主窗体"; return false; }

            Form f = form as Form;
            string errLocal = "";
            bool ok = false;

            Action work = delegate
            {
                try
                {
                    object chatLock = GetField(form, "chatLock");
                    IList chat = GetField(form, "chat") as IList;
                    if (chat == null) { errLocal = "对话列表未就绪"; return; }

                    Type msgType = form.GetType().GetNestedType("Msg", Flags);
                    if (msgType == null) { errLocal = "Msg 类型不可用"; return; }

                    int round = 0;
                    object roundObj = GetField(form, "chatRound");
                    if (roundObj is int) round = (int)roundObj;
                    round++;
                    SetField(form, "chatRound", round);

                    if ((round - 1) % 10 == 0)
                    {
                        object divMsg = Activator.CreateInstance(msgType);
                        SetField(divMsg, "Divider", true);
                        SetField(divMsg, "Text", DateTime.Now.ToString("HH:mm"));
                        tracked[divMsg] = new MsgTrack { DeliveredText = true, DeliveredAudio = true, Skip = true };
                        if (chatLock != null) lock (chatLock) { chat.Add(divMsg); }
                        else chat.Add(divMsg);
                    }

                    string ownerName = (CallMethod(form, "MemOwner") as string) ?? "主人";
                    string ownerQq = ((GetField(form, "ownerQq") as string) ?? "").Trim();

                    object userMsg = Activator.CreateInstance(msgType);
                    SetField(userMsg, "Me", true);
                    SetField(userMsg, "Text", txt);
                    SetField(userMsg, "Who", ownerName);
                    SetField(userMsg, "Owner", true);
                    SetField(userMsg, "Qq", ownerQq);

                    // Track as self-sent so Poll does not echo it back to ChatWindow
                    tracked[userMsg] = new MsgTrack
                    {
                        LastText = txt,
                        ChangedAt = DateTime.UtcNow,
                        DeliveredText = true,
                        DeliveredAudio = true,
                        SelfSent = true
                    };
                    lastUserTurnAt = DateTime.UtcNow;

                    try { CallMethod(form, "SetPluginContext", 0L, 0L, ownerName, true); }
                    catch { }

                    SetField(form, "chatFollow", true);
                    SetField(form, "chatScroll", int.MaxValue);
                    if (chatLock != null) lock (chatLock) { chat.Add(userMsg); }
                    else chat.Add(userMsg);

                    CallMethod(form, "MemTrimChat");
                    SetField(form, "lastSend", DateTime.Now);
                    if (f != null && !f.IsDisposed) f.Invalidate();

                    // Check plugin command pipeline (same as SendChat)
                    MethodInfo runCmd = form.GetType().GetMethod("RunPluginCommand", Flags);
                    if (runCmd != null)
                    {
                        object[] cArgs = new object[] { txt, false, null };
                        string cmdReply = runCmd.Invoke(form, cArgs) as string;
                        bool handled = cArgs[1] is bool && (bool)cArgs[1];
                        if (handled)
                        {
                            CallMethod(form, "SaveDesktopPluginReply", userMsg, cmdReply, cArgs[2] as string);
                            ok = true;
                            return;
                        }
                    }

                    object hitSafe = CallMethod(form, "HitSafeWord", txt);
                    if (hitSafe is bool && (bool)hitSafe)
                    {
                        CallMethod(form, "SaveChat");
                        ok = true;
                        return;
                    }

                    object cfgObj = CallMethod(form, "ModelConfigured");
                    bool configured = cfgObj is bool && (bool)cfgObj;
                    object onObj = GetField(form, "modelOn");
                    bool online = onObj is bool && (bool)onObj;
                    if (!configured || !online)
                    {
                        CallMethod(form, "SaveChat");
                        errLocal = "Dualis 模型未开启或尚未连接哦~";
                        return;
                    }

                    SetField(userMsg, "PetCorrectionOf", replaces);
                    pendingPetReply = CallMethod(form, "DispatchChatReply", userMsg, txt, null);
                    ok = true;
                }
                catch (Exception ex)
                {
                    errLocal = "同步主对话异常：" + ex.GetType().Name + " - " + ex.Message;
                    if (log != null) { try { log("[Lanxi] " + errLocal); } catch { } }
                }
            };

            if (!Available(f)) { error = "主窗口已关闭"; return false; }
            if (f != null && f.InvokeRequired)
            {
                try { f.Invoke((Action)delegate { if (Available(f)) work(); }); }
                catch (Exception ex) { error = ex.Message; return false; }
            }
            else
            {
                work();
            }

            error = errLocal;
            return ok;
        }

        internal bool TriggerScreenPeekSplitBrain(
            object form,
            string wireText,
            string rawText,
            string userQuestion,
            bool isAuto,
            out string error,
            Action<string> log = null)
        {
            error = "";
            if (bridgeHost != null)
            {
                if (stopped) { error = "主窗口已关闭"; return false; }
                object uHandle, rHandle;
                if (!bridgeHost.TriggerPetScreenPeek(wireText, rawText, userQuestion, isAuto, out uHandle, out rHandle, out error))
                    return false;
                string qClean = (userQuestion ?? "").Trim();
                if (uHandle != null && qClean.Length > 0)
                {
                    tracked[uHandle] = new MsgTrack
                    {
                        LastText = qClean,
                        ChangedAt = DateTime.UtcNow,
                        DeliveredText = true,
                        DeliveredAudio = true,
                        SelfSent = true
                    };
                    lastUserTurnAt = DateTime.UtcNow;
                }
                else if (!isAuto) lastUserTurnAt = DateTime.UtcNow;
                else forceProactiveUntil = DateTime.UtcNow.AddSeconds(25);
                if (rHandle != null)
                {
                    pendingPetReply = rHandle;
                    pendingPetRound = null;
                    tracked[rHandle] = new MsgTrack
                    {
                        LastText = "",
                        ChangedAt = DateTime.UtcNow,
                        ForceProactive = isAuto
                    };
                }
                return true;
            }
            if (form == null) { error = "未找到主窗体"; return false; }

            Form f = form as Form;
            string errLocal = "";
            bool ok = false;

            Action work = delegate
            {
                try
                {
                    object chatLock = GetField(form, "chatLock");
                    IList chat = GetField(form, "chat") as IList;
                    if (chat == null) { errLocal = "对话列表未就绪"; return; }

                    Type msgType = form.GetType().GetNestedType("Msg", Flags);
                    if (msgType == null) { errLocal = "Msg 类型不可用"; return; }

                    object cfgObj = CallMethod(form, "ModelConfigured");
                    bool configured = cfgObj is bool && (bool)cfgObj;
                    object onObj = GetField(form, "modelOn");
                    bool online = onObj is bool && (bool)onObj;
                    if (!configured || !online)
                    {
                        errLocal = "Dualis 模型未开启或尚未连接哦~";
                        return;
                    }

                    MethodInfo chatWorker = form.GetType().GetMethod("ChatWorker", Flags);
                    if (chatWorker == null || chatWorker.GetParameters().Length != 6)
                    { errLocal = "主对话接口不可用"; return; }

                    string ownerName = (CallMethod(form, "MemOwner") as string) ?? "主人";
                    string ownerQq = ((GetField(form, "ownerQq") as string) ?? "").Trim();

                    try { CallMethod(form, "SetPluginContext", 0L, 0L, ownerName, true); }
                    catch { }

                    object userMsg = null;
                    string qClean = (userQuestion ?? "").Trim();
                    if (qClean.Length > 0)
                    {
                        userMsg = Activator.CreateInstance(msgType);
                        SetField(userMsg, "Me", true);
                        SetField(userMsg, "Text", qClean);
                        SetField(userMsg, "Who", ownerName);
                        SetField(userMsg, "Owner", true);
                        SetField(userMsg, "Qq", ownerQq);

                        tracked[userMsg] = new MsgTrack
                        {
                            LastText = qClean,
                            ChangedAt = DateTime.UtcNow,
                            DeliveredText = true,
                            DeliveredAudio = true,
                            SelfSent = true
                        };
                        lastUserTurnAt = DateTime.UtcNow;

                        if (chatLock != null) lock (chatLock) { chat.Add(userMsg); }
                        else chat.Add(userMsg);
                    }
                    else if (!isAuto)
                    {
                        lastUserTurnAt = DateTime.UtcNow;
                    }
                    else
                    {
                        forceProactiveUntil = DateTime.UtcNow.AddSeconds(25);
                    }

                    object replyMsg = Activator.CreateInstance(msgType);
                    SetField(replyMsg, "Me", false);
                    SetField(replyMsg, "Text", "");

                    pendingPetReply = replyMsg;
                    tracked[replyMsg] = new MsgTrack
                    {
                        LastText = "",
                        ChangedAt = DateTime.UtcNow,
                        ForceProactive = isAuto
                    };

                    SetField(form, "chatFollow", true);
                    SetField(form, "chatScroll", int.MaxValue);
                    if (chatLock != null) lock (chatLock) { chat.Add(replyMsg); }
                    else chat.Add(replyMsg);

                    CallMethod(form, "MemTrimChat");
                    CallMethod(form, "SaveChat");
                    if (f != null && !f.IsDisposed) f.Invalidate();

                    var worker = new System.Threading.Thread((System.Threading.ThreadStart)delegate
                    {
                        try
                        {
                            if (!Available(f)) throw new OperationCanceledException();
                            chatWorker.Invoke(form, new object[] { wireText ?? "", replyMsg, false, null, rawText ?? "", userMsg });
                        }
                        catch (Exception ex)
                        {
                            if (chatLock != null)
                                lock (chatLock)
                                    if (string.IsNullOrEmpty(GetField(replyMsg, "Text") as string)) chat.Remove(replyMsg);
                            if (log != null) { try { log("[Lanxi] SplitBrain Vision invoke error: " + ex.GetType().Name + " - " + ex.Message); } catch { } }
                        }
                    }) { IsBackground = true };
                    worker.Start();
                    ok = true;
                }
                catch (Exception ex)
                {
                    errLocal = "触发双脑看屏异常：" + ex.GetType().Name + " - " + ex.Message;
                    if (log != null) { try { log("[Lanxi] " + errLocal); } catch { } }
                }
            };

            if (!Available(f)) { error = "主窗口已关闭"; return false; }
            if (f != null && f.InvokeRequired)
            {
                try { f.Invoke((Action)delegate { if (Available(f)) work(); }); }
                catch (Exception ex) { error = ex.Message; return false; }
            }
            else
            {
                work();
            }

            error = errLocal;
            return ok;
        }
    }
}
