/**
 * Tells the search engines of IndexNow (Bing, which ChatGPT and Copilot search with, Yandex, Naver, Seznam) which pages
 * of the live site exist, so they crawl them now instead of when they next pass by. Google and Baidu do not take it.
 * Run it after a deploy that changes many pages:
 *
 *   bun run indexnow           send every URL of the live sitemap
 *   bun run indexnow --check   only check that the key file is live, and count the URLs
 *
 * The key is public by design: serving it at /<key>.txt is what shows that the sender owns the site.
 */
export {};

const host = 'ecs.xgamedev.net';
const key = 'fcc731650b666425d7482490c9c05103';
const keyLocation = `https://${host}/${key}.txt`;

async function get(url: string) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
  return response.text();
}

if ((await get(keyLocation)).trim() !== key)
  throw new Error(
    `${keyLocation} does not hold the key: deploy the site first`,
  );
const urlList = [
  ...(await get(`https://${host}/sitemap.xml`)).matchAll(/<loc>(.*?)<\/loc>/g),
].map((match) => match[1]);
console.log(`The key is live; the sitemap has ${urlList.length} URLs`);

if (!process.argv.includes('--check')) {
  const response = await fetch('https://api.indexnow.org/indexnow', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json; charset=utf-8' },
    body: JSON.stringify({ host, key, keyLocation, urlList }),
  });
  // 200: taken; 202: taken, the key is checked later; 403: a new key is still being checked
  if (response.status === 403) {
    console.error(
      'IndexNow is still checking the key (a new one takes a while): run this again in a few hours. Nothing was sent.',
    );
    process.exit(1);
  }
  if (!response.ok)
    throw new Error(
      `IndexNow: HTTP ${response.status} ${await response.text()}`,
    );
  console.log(`IndexNow took them (HTTP ${response.status})`);
}
