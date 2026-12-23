# Hosting the web version

## What to upload

Upload the whole build folder and keep the folder names exactly as they are. Names are case-sensitive on most servers.

| Folder or file | What it is |
|---|---|
| `index.html`, `TemplateData/` | The page |
| `BuildDesktop/` | The game, for computers and phones |
| `StreamingAssets/assetbundles/`, `StreamingAssets/aa/` | Content that loads while playing |
| `StreamingAssets/IntroVideo/` | The intro video |
| `StreamingAssets/MinigameVideos/` | The minigame videos. Easy to miss, and without it those videos don't play |

The page looks for the game in `BuildDesktop`. Unity itself writes a folder called `Build`: rename it to `BuildDesktop`. Phones use the same files and switch to the phone version while starting, so a `BuildMobile` folder from an older version can be deleted.

Built with Brotli on Linux or macOS? Those `.unityweb` files may be readable only by you, and the website then answers `403`. Make them readable before uploading: `chmod 644 BuildDesktop/*`.

After an update, upload `StreamingAssets` and the game folders together. An old one doesn't work with a new one.

## Gzip or Brotli

| | Gzip (default) | Brotli |
|---|---|---|
| First download, measured in December 2026 | 330 MB | 289 MB |
| Works on | any server | HTTPS only |
| Server setting | recommended | needed for a normal start |
| Title screen appears, with the server setting | not measured | 8-9 seconds |
| Title screen appears, without it | 10-11 seconds | 16-17 seconds |
| Build time | shorter | several minutes longer |

The start times are from a fast PC that ran the website itself, so they are mostly unpacking. Over the internet, add the download time.

Pick Brotli with the **Brotli Compression** box under WebGL in the Client Build window. From the command line, run `WebGLBuild.RunBrotli` instead of `WebGLBuild.Run`.

Without the setting below, both kinds still start: the page unpacks the files itself, which is slower and uses more memory.

## Server settings

The files ending in `.unityweb` are already compressed. The server has to say so, and must not compress them again.

- Gzip build: `Content-Encoding: gzip`
- Brotli build: `Content-Encoding: br`
- `.wasm.unityweb` also needs `Content-Type: application/wasm`, so the browser can start it while it downloads.

Set these for the `.unityweb` files only, never for `StreamingAssets`. Use the line that matches the build: the wrong one stops the game from loading. Don't send `br` over plain HTTP.

### nginx

```nginx
location ~ \.unityweb$ {
    gzip off;
    # Use br for a Brotli build
    add_header Content-Encoding gzip;
    types { }
    default_type application/octet-stream;

    location ~ \.wasm\.unityweb$ {
        gzip off;
        add_header Content-Encoding gzip;
        types { }
        default_type application/wasm;
    }
}
```

### Apache (`.htaccess`, needs `mod_headers` and `AllowOverride FileInfo`)

```apache
<FilesMatch "\.unityweb$">
    SetEnv no-gzip 1
    SetEnv no-brotli 1
    ForceType application/octet-stream
    # Use br for a Brotli build
    Header set Content-Encoding gzip
</FilesMatch>
<FilesMatch "\.wasm\.unityweb$">
    ForceType application/wasm
</FilesMatch>
```

### Caddy

```
@game path *.unityweb
# Use br for a Brotli build
header @game Content-Encoding gzip
@wasm path *.wasm.unityweb
header @wasm Content-Type application/wasm
```

## Check it

Replace the address and file name with your own:

```
curl -sI https://example.com/BuildDesktop/webgl.wasm.unityweb
curl -sI https://example.com/StreamingAssets/MinigameVideos/SystemDefender/mg_sdef_Transition.webm
```

- The first one should show the `Content-Encoding` of your build and `Content-Type: application/wasm`.
- The second one should show `200` and a video type, not `404`.
- In the browser console, "You can reduce startup time if you configure your web server" means the setting isn't active.
