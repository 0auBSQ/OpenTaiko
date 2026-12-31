// OPDK_FOLDER: folder of opdk.dll and opdk.lib, or of libopdk.so
fn main() {
    println!("cargo:rerun-if-env-changed=OPDK_FOLDER");
    if let Ok(folder) = std::env::var("OPDK_FOLDER") {
        println!("cargo:rustc-link-search=native={folder}");
    }
}
