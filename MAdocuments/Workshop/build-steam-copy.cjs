const fs = require('fs');
const path = require('path');

function inline(text) {
  return text
    .replace(/\[([^\]]+)\]\((https:\/\/[^\s)]+)\)/g, '[url=$2]$1[/url]')
    .replace(/\*\*(.+?)\*\*/g, '[b]$1[/b]')
    .replace(/^\*([^*]+)\*$/g, '[i]$1[/i]');
}

function convert(markdown, expectedSpoilers) {
  const out = [];
  let list = null;
  function closeList() {
    if (list) out.push('[/' + list + ']');
    list = null;
  }
  for (const line of markdown.split(/\r?\n/)) {
    const marker = line.match(/^<!-- (?:OPTIONAL_AFTERWORD|SPOILER)_(START|END) -->$/);
    let match;
    if (marker) {
      closeList();
      out.push(marker[1] === 'START' ? '[spoiler]' : '[/spoiler]');
    } else if ((match = line.match(/^(#{1,3}) (.*)$/))) {
      closeList();
      const heading = match[1].length === 3 ? 'h2' : 'h1';
      out.push('[' + heading + ']' + inline(match[2]) + '[/' + heading + ']');
    } else if ((match = line.match(/^- (.*)$/))) {
      if (list !== 'list') {
        closeList();
        out.push('[list]');
        list = 'list';
      }
      out.push('[*]' + inline(match[1]));
    } else if ((match = line.match(/^\d+\. (.*)$/))) {
      if (list !== 'olist') {
        closeList();
        out.push('[olist]');
        list = 'olist';
      }
      out.push('[*]' + inline(match[1]));
    } else {
      closeList();
      out.push(inline(line));
    }
  }
  closeList();
  const bbcode = out.join('\n');
  const stack = [];
  for (const tag of bbcode.matchAll(/\[(\/?)(h1|h2|h3|b|i|u|list|olist|spoiler|url)(?:=[^\]]+)?\]/g)) {
    if (!tag[1]) stack.push(tag[2]);
    else if (stack.pop() !== tag[2]) throw Error('Unbalanced ' + tag[0]);
  }
  if (stack.length) throw Error('Unclosed ' + stack);
  if ((bbcode.match(/\[spoiler\]/g) || []).length !== expectedSpoilers) {
    throw Error('Unexpected spoiler block count');
  }
  if (/<!--|^#{1,3} |\*\*|\]\(https:/m.test(bbcode)) {
    throw Error('Unconverted Markdown');
  }
  return bbcode;
}

const documents = [
  { source: 'KO_DESCRIPTION.md', target: 'KO_STEAM_BBCODE.txt', spoilers: 1 },
  { source: 'KO_GUIDE_PROGRESS.md', target: 'KO_GUIDE_PROGRESS_STEAM.txt', spoilers: 0 },
  { source: 'KO_GUIDE_CIPHER.md', target: 'KO_GUIDE_CIPHER_STEAM.txt', spoilers: 3 }
];
const reports = documents.map(document => {
  const markdown = fs.readFileSync(path.join(__dirname, document.source), 'utf8');
  const bbcode = convert(markdown, document.spoilers);
  fs.writeFileSync(path.join(__dirname, document.target), bbcode);
  return {
    source: document.source,
    target: document.target,
    markdownCharacters: markdown.length,
    steamCharacters: bbcode.length,
    links: [...bbcode.matchAll(/\[url=([^\]]+)\]/g)].map(match => match[1]),
    balancedBBCode: true,
    spoilerBlocks: document.spoilers,
    noUnconvertedMarkdown: true
  };
});
const report = {
  date: '2026-11-27',
  documents: reports,
  scope: 'Local drafts only; no workshop publication or game file changes',
  verification: 'Source/XML checked; Steam editor rendering and in-game walkthrough not tested'
};
fs.writeFileSync(path.join(__dirname, 'COPY_CHECK.json'), JSON.stringify(report, null, 2));
console.log(JSON.stringify(report, null, 2));