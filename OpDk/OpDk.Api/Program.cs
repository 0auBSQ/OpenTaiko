// OpDk.Api bind <file.cs>: C functions for the engine's classes
// OpDk.Api list <folder>: header, Python and Rust files of the library's functions
using OpDk.Api;

Docs.Read(AppContext.BaseDirectory);
#if LIST
if (args is ["list", var folder]) { List.Write(folder); return 0; }
#else
if (args is ["bind", var file]) { Bind.Write(file); return 0; }
#endif
Console.Error.WriteLine("bind <file.cs>, or with -p:ApiStep=list: list <folder>");
return 1;
