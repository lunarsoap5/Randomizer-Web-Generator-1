type obj = { [key: string]: any };

export function filterKeys(
  obj: { [key: string]: any },
  keys: string[] | string
): object {
  if (
    !obj ||
    typeof obj !== 'object' ||
    !keys ||
    (typeof keys !== 'string' && !Array.isArray(keys))
  ) {
    return obj;
  }

  let willChange = false;

  const keysArr = typeof keys === 'string' ? [keys] : keys;
  const keysToFilterDict = keysArr.reduce(
    (acc: { [key: string]: any }, key: string) => {
      acc[key] = true;
      if (Object.prototype.hasOwnProperty.call(obj, key)) {
        willChange = true;
      }
      return acc;
    },
    Object.create(null)
  );

  if (!willChange) {
    return obj;
  }

  return Object.keys(obj).reduce(
    (newObj: { [key: string]: any }, key: string) => {
      if (!keysToFilterDict[key]) {
        newObj[key] = obj[key];
      }
      return newObj;
    },
    Object.create(null)
  );
}

export function filter(
  obj: obj,
  predicate: (key: string, value: any) => boolean
): obj {
  const result: obj = Object.create(null);
  for (const [key, value] of Object.entries(obj)) {
    if (predicate(key, value)) {
      result[key] = value;
    }
  }
  return result;
}
