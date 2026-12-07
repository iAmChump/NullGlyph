const repository = 'iAmChump/NullGlyph';

async function loadInstaller() {
  try {
    const response = await fetch('https://api.github.com/repos/' + repository + '/releases/latest');
    if (!response.ok) return;
    const release = await response.json();
    if (!/^v\d+\.\d+\.\d+$/.test(release.tag_name)) return;
    const version = release.tag_name.slice(1);
    const file = 'NullGlyph-Setup-' + version + '.exe';
    const asset = release.assets.find(item => item.name === file && item.state === 'uploaded');
    if (!asset) return;
    document.getElementById('download').href =
      'https://github.com/' + repository + '/releases/download/' + release.tag_name + '/' + file;
    document.getElementById('release-detail').textContent =
      'v' + version + ' · ' + Math.round(asset.size / 1048576) + ' MiB · MIT-licensed code';
  } catch {
    // The download button still opens the release page if GitHub's API is unavailable.
  }
}

loadInstaller();
