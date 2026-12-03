const retryDelays = [400, 800, 1200, 1800, 2600];

export async function retryGet(get, wait = delay => new Promise(resolve => setTimeout(resolve, delay))) {
  for (const delay of retryDelays) {
    try { return await get(); }
    catch (error) {
      if (error?.status !== 502 && error?.status !== 503 && !(error instanceof TypeError)) throw error;
      await wait(delay);
    }
  }
  return get();
}
