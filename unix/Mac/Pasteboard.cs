namespace VoiceInput.Desktop.Mac;

sealed class Pasteboard
{
    readonly List<nint> _items = [];
    nint _ours;

    static nint Board => ObjC.Call(ObjC.Class("NSPasteboard"), "generalPasteboard");

    public void Save()
    {
        using var pool = ObjC.Autorelease();
        Forget();
        var items = ObjC.Call(Board, "pasteboardItems");
        for (var i = 0; i < Count(items); i++)
        {
            var item = At(items, i);
            var copy = ObjC.Call(ObjC.Class("NSPasteboardItem"), "new");
            var kinds = ObjC.Call(item, "types");
            for (var j = 0; j < Count(kinds); j++)
            {
                var kind = At(kinds, j);
                var data = ObjC.Call(item, "dataForType:", kind);
                if (data != 0)
                    ObjC.Call(copy, "setData:forType:", data, kind);
            }
            _items.Add(copy);
        }
    }

    public void Put(string text)
    {
        using var pool = ObjC.Autorelease();
        var item = ObjC.Call(ObjC.Call(ObjC.Class("NSPasteboardItem"), "new"), "autorelease");
        ObjC.Call(item, "setString:forType:", ObjC.Text(text), ObjC.Text("public.utf8-plain-text"));
        ObjC.Call(item, "setString:forType:", ObjC.Text(""), ObjC.Text("org.nspasteboard.TransientType"));
        ObjC.Call(Board, "clearContents");
        ObjC.Call(Board, "writeObjects:", ObjC.Call(ObjC.Class("NSArray"), "arrayWithObject:", item));
        _ours = ObjC.Call(Board, "changeCount");
    }

    public void Restore()
    {
        using var pool = ObjC.Autorelease();
        if (_ours != 0 && ObjC.Call(Board, "changeCount") == _ours)
        {
            var items = ObjC.Call(ObjC.Class("NSMutableArray"), "array");
            foreach (var item in _items)
                ObjC.Call(items, "addObject:", item);
            ObjC.Call(Board, "clearContents");
            if (_items.Count > 0)
                ObjC.Call(Board, "writeObjects:", items);
        }
        _ours = 0;
        Forget();
    }

    void Forget()
    {
        foreach (var item in _items)
            ObjC.Call(item, "release");
        _items.Clear();
    }

    static nint Count(nint array) => array == 0 ? 0 : ObjC.Call(array, "count");
    static nint At(nint array, nint index) => ObjC.Call(array, "objectAtIndex:", index);
}
