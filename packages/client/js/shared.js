(function () {
  const $ = window.$;

  const RawSettingType = {
    nineBitWithEndOfListPadding: 'nineBitWithEndOfListPadding',
    bitString: 'bitString',
    xBitNum: 'xBitNum',
    rgb: 'rgb',
    midnaHairBase: 'midnaHairBase',
    midnaHairTips: 'midnaHairTips',
  };

  const RecolorId = {
    herosClothes: 0x00, // Cap and Body
    zoraArmorPrimary: 0x01,
    zoraArmorSecondary: 0x02,
    zoraArmorHelmet: 0x03,
  };

  const RecolorDefType = {
    twentyFourBitRgb: 0b0,
    randomAnyPalette: 0b1,
    randomByMath: 0b10,
    paletteEntry: 0b11,
    randomWithinPalette: 0b100,
  };

  const Region = {
    All: 0,
    USA: 1,
    EUR: 2,
    JAP: 3,
    WUS: 4,
    WEU: 5,
    WJP: 6,
    WU2: 7,
  };
  const regionBitLength = 3;

  const EurLanguageTag = {
    English: 0,
    Deutsch: 2,
    Español: 4,
    Français: 1,
    Italiano: 3,
  };
  const eurLangTagBitLength = 3;

  const encodingChars =
    '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_';

  function encodeBits(bitString) {
    const missingChars = (6 - (bitString.length % 6)) % 6;
    bitString += '0'.repeat(missingChars);

    let charString = '';

    let index = 0;
    while (index < bitString.length) {
      const bits = bitString.substring(index, index + 6);
      const charIndex = parseInt(bits, 2);
      charString += encodingChars[charIndex];

      index += 6;
    }

    return charString;
  }

  function sixBitCharsToBitString(sixBitChars) {
    if (!sixBitChars) {
      return '';
    }

    let result = '';

    for (let i = 0; i < sixBitChars.length; i++) {
      result += numToPaddedBits(encodingChars.indexOf(sixBitChars[i]), 6);
    }

    return result;
  }

  function genEncodeAsVlqX(numBitDef) {
    if (numBitDef < 3 || numBitDef > 4) {
      throw new Error(`Only valid for 3 or 4; provided ${numBitDef}`);
    }

    const xBitNumber = Math.pow(2, numBitDef);
    const max = (1 << xBitNumber) - 1;

    return function encodeAsVlqX(num) {
      if (num < 0 || num > max) {
        throw new Error(`Given num ${num} is outside of range 0-${max}.`);
      }

      if (num < 2) {
        return '0'.repeat(numBitDef) + num;
      }

      let bitsNeeded = 1;
      for (let i = 2; i <= xBitNumber; i++) {
        const oneOverMax = 1 << i;
        if (num < oneOverMax) {
          bitsNeeded = i - 1;
          break;
        }
      }

      return (
        numToPaddedBits(bitsNeeded, numBitDef) + num.toString(2).substring(1)
      );
    };
  }

  function genDecodeVlqX(numBitDef) {
    if (numBitDef < 3 || numBitDef > 4) {
      throw new Error(`Only valid for 3 or 4; provided ${numBitDef}`);
    }

    return function (str) {
      const bitsToRead = parseInt(str.substring(0, numBitDef), 2);
      if (bitsToRead === 0) {
        return parseInt(str.substring(numBitDef, numBitDef + 1), 2);
      }

      return (
        (1 << bitsToRead) +
        parseInt(str.substring(numBitDef, numBitDef + bitsToRead), 2)
      );
    };
  }

  const encodeAsVlq8 = genEncodeAsVlqX(3);
  const decodeVlq8 = genDecodeVlqX(3);

  const encodeAsVlq16 = genEncodeAsVlqX(4);
  const decodeVlq16 = genDecodeVlqX(4);

  /**
   * Adds '0' chars to front of bitStr such that the returned string length is
   * equal to the provided size. If bitStr.length > size, simply returns bitStr.
   *
   * @param {string} str String of '0' and '1' chars
   * @param {number} size Desired length of resultant string.
   * @return {string}
   */
  function padBits2(str, size) {
    const numZeroesToAdd = size - str.length;
    if (numZeroesToAdd <= 0) {
      return str;
    }

    let ret = '';
    for (let i = 0; i < numZeroesToAdd; i++) {
      ret += '0';
    }
    return ret + str;
  }

  /**
   * Converts a number to a bit string of a specified length.
   *
   * @param {number} number Number to convert to bit string.
   * @param {number} strLength Length of string to return.
   * @return {string} Bit string of specified length.
   */
  function numToPaddedBits(number, strLength) {
    return padBits2(number.toString(2), strLength);
  }

  function encodeSettings(version, idChar, valuesArr) {
    let bitString = '';

    valuesArr.forEach((value) => {
      if (typeof value === 'boolean') {
        bitString += value ? '1' : '0';
      } else if (typeof value === 'string') {
        let asNum = parseInt(value, 10);
        if (Number.isNaN(asNum)) {
          asNum = 0;
        }
        bitString += numToPaddedBits(asNum, 4);
      } else if (typeof value === 'object') {
        if (value === null) {
          // triple-equals here is intentional for now
          bitString += '0';
        } else if (value.type === RawSettingType.bitString) {
          bitString += value.bitString;
        } else if (value.type === RawSettingType.xBitNum) {
          bitString += numToPaddedBits(value.value, value.bitLength);
        }
      }
    });

    const extraBits = bitString.length % 6;
    const bitsAsChars = encodeBits(bitString);
    const ver = version.toString(16);

    let numLengthChars = 0;
    for (let i = 1; i < 6; i++) {
      const maxNum = (1 << (i * 6)) - 1;
      if (bitsAsChars.length <= maxNum) {
        numLengthChars = i;
        break;
      }
    }

    const lengthChar = encodeBits(
      numToPaddedBits((extraBits << 3) + numLengthChars, 6)
    );
    const lenChars = encodeBits(
      numToPaddedBits(bitsAsChars.length, numLengthChars * 6)
    );

    return ver + idChar + lengthChar + lenChars + bitsAsChars;
  }

  function genStartingItemsBits() {
    let bits = '';

    $('#baseImportantItemsListbox')
      .find('input[type="checkbox"]')
      .each(function () {
        if ($(this).prop('checked')) {
          const itemId = parseInt($(this).attr('data-itemId'), 10);
          bits += numToPaddedBits(itemId, 9);
        }
      });

    $('#baseImportantItemsListbox')
      .find('input[type="range"]')
      .each(function () {
        const val = parseInt(this.value, 10);
        if (!Number.isNaN(val)) {
          const itemId = parseInt($(this).attr('data-itemId'), 10);
          for (let i = 0; i < val; i++) {
            bits += numToPaddedBits(itemId, 9);
          }
        }
      });

    bits += '111111111';

    return {
      type: RawSettingType.bitString,
      bitString: bits,
    };
  }

  function genExcludedChecksBits() {
    let bits = '';

    $('#baseExcludedChecksListbox')
      .find('input[type="checkbox"]')
      .each(function () {
        if ($(this).prop('checked')) {
          const checkId = parseInt($(this).attr('data-checkId'), 10);
          bits += numToPaddedBits(checkId, 10);
        }
      });

    bits += '1111111111';

    return {
      type: RawSettingType.bitString,
      bitString: bits,
    };
  }

  function genLogicalTricksBits() {
    let bits = '';

    $('#logicalTricksListbox')
      .find('input[type="checkbox"]')
      .each(function () {
        if ($(this).prop('checked')) {
          const trickId = parseInt($(this).attr('data-trickId'), 10);
          bits += numToPaddedBits(trickId, 10);
        }
      });

    bits += '1111111111';

    return {
      type: RawSettingType.bitString,
      bitString: bits,
    };
  }

  function genPlandoBits() {
    let bits = '';
    $('.plandoListItem').each(function () {
      const itemId = parseInt($(this).attr('data-itemid'), 10);
      const checkId = parseInt($(this).attr('data-checkid'), 10);
      bits += numToPaddedBits(checkId, 10);
      bits += numToPaddedBits(itemId, 9);
    });
    if (bits.length < 1) {
      bits = '0';
    } else {
      bits = '1' + bits + '1111111111';
    }

    return {
      type: RawSettingType.bitString,
      bitString: bits,
    };
  }

  function getVal(id) {
    const $el = $('#' + id);
    if ($el.prop('nodeName') === 'INPUT' && $el.attr('type') === 'checkbox') {
      return $el.prop('checked');
    }

    return $el.val();
  }

  function isEnumWithinRange(maxBits, enumVal) {
    if (maxBits > 30) {
      return false;
    }
    const val = parseInt(enumVal, 10);
    if (Number.isNaN(val)) {
      return false;
    }

    const maxValPlusOne = 1 << maxBits;

    return enumVal < maxValPlusOne;
  }

  function genTunicRecolorDef(selectElId) {
    const select = document.getElementById(selectElId);
    const selectedOption = select.children[select.selectedIndex];

    if (selectedOption.hasAttribute('data-rgb')) {
      return {
        type: RecolorDefType.twentyFourBitRgb,
        recolorId: RecolorId.herosClothes,
        value: parseInt(selectedOption.getAttribute('data-rgb'), 16),
      };
    }

    return null;
  }

  function genRecolorBits(recolorDefs) {
    if (!recolorDefs) {
      return false;
    }

    const version = 0;

    function isValidRecolorDef(recolorDef) {
      // Temp implementation until add support for more types.
      if (!recolorDef) {
        return false;
      }

      if (recolorDef.type === RecolorDefType.twentyFourBitRgb) {
        return recolorDef.value >= 0 && recolorDef.value <= 0x00ffffff;
      }

      return false;
    }

    // Process all recolorDefs
    recolorDefs = recolorDefs.filter(isValidRecolorDef);

    recolorDefs.sort(function (defA, defB) {
      return defA.recolorId - defB.recolorId;
    });

    if (recolorDefs.length < 1) {
      return false;
    }

    const enabledRecolorIds = {};
    let valuesBits = '';

    recolorDefs.forEach(function (recolorDef) {
      // Temp implementation until add support for more types.
      if (recolorDef.type === RecolorDefType.twentyFourBitRgb) {
        enabledRecolorIds[recolorDef.recolorId] = 1;
        valuesBits +=
          numToPaddedBits(recolorDef.type, 3) +
          numToPaddedBits(recolorDef.value, 24);
      }
    });

    const smallestRecolorId = recolorDefs[0].recolorId;
    const largestRecolorId = recolorDefs[recolorDefs.length - 1].recolorId;

    let bitString = '1'; // for on/off
    bitString += encodeAsVlq16(version);
    bitString += encodeAsVlq16(smallestRecolorId);
    bitString += encodeAsVlq16(largestRecolorId);

    for (let i = smallestRecolorId; i <= largestRecolorId; i++) {
      bitString += enabledRecolorIds[i] ? '1' : '0';
    }

    bitString += valuesBits;

    return {
      type: RawSettingType.bitString,
      bitString: bitString,
    };
  }

  function genSSettingsFromUi() {
    // Increment the version when you make changes to the format. Need to make
    // sure you don't break backwards compatibility!!
    const sSettingsVersion = 7;

    const values = [
      { id: 'logicRulesFieldset', bitLength: 2 },
      { id: 'castleRequirementsFieldset', bitLength: 3 },
      { id: 'palaceRequirementsFieldset', bitLength: 2 },
      { id: 'faronLogicFieldset', bitLength: 1 },
      { id: 'goldenBugsCheckbox' },
      { id: 'skyCharacterCheckbox' },
      { id: 'giftsFromNPCsCheckbox' },
      { id: 'poeSettingsFieldset', bitLength: 2 },
      { id: 'shopItemsCheckbox' },
      { id: 'hiddenSkillsCheckbox' },
      { id: 'ftSmallKeyFieldset', bitLength: 3 },
      { id: 'gmSmallKeyFieldset', bitLength: 3 },
      { id: 'lbtSmallKeyFieldset', bitLength: 3 },
      { id: 'agSmallKeyFieldset', bitLength: 3 },
      { id: 'sprSmallKeyFieldset', bitLength: 3 },
      { id: 'totSmallKeyFieldset', bitLength: 3 },
      { id: 'citsSmallKeyFieldset', bitLength: 3 },
      { id: 'potSmallKeyFieldset', bitLength: 3 },
      { id: 'hcSmallKeyFieldset', bitLength: 3 },
      { id: 'ftBigKeyFieldset', bitLength: 3 },
      { id: 'gmBigKeyFieldset', bitLength: 3 },
      { id: 'lbtBigKeyFieldset', bitLength: 3 },
      { id: 'agBigKeyFieldset', bitLength: 3 },
      { id: 'sprBigKeyFieldset', bitLength: 3 },
      { id: 'totBigKeyFieldset', bitLength: 3 },
      { id: 'citsBigKeyFieldset', bitLength: 3 },
      { id: 'potBigKeyFieldset', bitLength: 3 },
      { id: 'hcBigKeyFieldset', bitLength: 3 },
      { id: 'ftMapAndCompassFieldset', bitLength: 3 },
      { id: 'gmMapAndCompassFieldset', bitLength: 3 },
      { id: 'lbtMapAndCompassFieldset', bitLength: 3 },
      { id: 'agMapAndCompassFieldset', bitLength: 3 },
      { id: 'sprMapAndCompassFieldset', bitLength: 3 },
      { id: 'totMapAndCompassFieldset', bitLength: 3 },
      { id: 'citsMapAndCompassFieldset', bitLength: 3 },
      { id: 'potMapAndCompassFieldset', bitLength: 3 },
      { id: 'hcMapAndCompassFieldset', bitLength: 3 },
      { id: 'introCheckbox' },
      { id: 'faronTwilightCheckbox' },
      { id: 'eldinTwilightCheckbox' },
      { id: 'lanayruTwilightCheckbox' },
      { id: 'mdhCheckbox' },
      { id: 'skipMinorCutscenesCheckbox' },
      { id: 'fastIBCheckbox' },
      { id: 'quickTransformCheckbox' },
      { id: 'transformAnywhereCheckbox' },
      { id: 'walletSizeFieldset', bitLength: 2 },
      { id: 'modifyShopModelsCheckbox' },
      { id: 'trapItemFieldset', bitLength: 3 },
      { id: 'barrenCheckbox' },
      { id: 'goronMinesEntranceFieldset', bitLength: 2 },
      { id: 'lakebedEntranceCheckbox' },
      { id: 'arbitersEntranceCheckbox' },
      { id: 'snowpeakEntranceCheckbox' },
      { id: 'groveEntranceCheckbox' },
      { id: 'totEntranceFieldset', bitLength: 3 },
      { id: 'cityEntranceCheckbox' },
      { id: 'instantTextCheckbox' },
      { id: 'openMapCheckbox' },
      { id: 'spinnerSpeedCheckbox' },
      { id: 'openDotCheckbox' },
      { id: 'itemScarcityFieldset', bitLength: 2 },
      { id: 'damageMagFieldset', bitLength: 3 },
      { id: 'bonksDoDamageCheckbox' },
      { id: 'shuffleFusedShadowsCheckbox' },
      { id: 'shuffleMirrorShardsCheckbox' },
      { id: 'skipMajorCutscenesCheckbox' },
      { id: 'noSmallKeysOnBossesCheckbox' },
      { id: 'todFieldset', bitLength: 3 },
      { id: 'hintDistributionFieldset', bitLength: 5 },
      { id: 'randomizeStartingPointCheckbox' },
      { id: 'hiddenRupeeCheckbox' },
      { id: 'gmShortcutCheckbox' },
      { id: 'hcShortcutCheckbox' },
      { id: 'iliaQuestFieldset', bitLength: 3 },
      { id: 'mirrorChamberFieldset', bitLength: 2 },
      { id: 'dungeonERFieldset', bitLength: 2 },
      { id: 'unpairedEntrancesCheckbox' },
      { id: 'decoupleEntrancesCheckbox' },
      { id: 'freestandingRupeeCheckbox' },
      { id: 'castleRequirementsSlider', bitLength: 6 },
      { id: 'castleBKRequirementsFieldset', bitLength: 3 },
      { id: 'castleBKRequirementsSlider', bitLength: 6 },
      { id: 'autoFillWalletCheckbox' },
      { id: 'skipBridgeDonationCheckbox' },
      { id: 'maloShopDonationSlider', bitLength: 11 },
      { id: 'hintImportanceFieldset', bitLength: 2 },
      { id: 'noPlandoHintsCheckbox' },
      { id: 'adjustHintsForCompletionistsCheckbox' },
      { id: 'hintDungeonEntrancesCheckbox' },
      { id: 'fishJournalCheckbox' },
      { id: 'legendaryLoachCheckbox' },
      { id: 'chestSizeCheckbox' },
      { id: 'grottoERCheckbox' },
      { id: 'caveERCheckbox' },
      { id: 'oneWayERCheckbox' },
      { id: 'interiorERCheckbox' },
      { id: 'exteriorERCheckbox' },
      { id: 'bossERCheckbox' },
      { id: 'animalConversationsCheckbox' },
      { id: 'spawnGWolvesCheckbox' },
      { id: 'minigameCheckbox' },
      { id: 'affordableDonationsCheckbox' },
      { id: 'ftShortcutCheckbox' },
      { id: 'lbtShortcutCheckbox' },
      { id: 'agShortcutCheckbox' },
      { id: 'sprShortcutCheckbox' },
      { id: 'citsShortcutCheckbox' },
      { id: 'citsShortcutFanCheckbox' },
      { id: 'potShortcutCheckbox' },
      { id: 'greatSpinCheckbox' },
    ].map(({ id, bitLength }) => {
      const val = getVal(id);
      if (bitLength) {
        // select
        return {
          type: RawSettingType.xBitNum,
          bitLength,
          value: parseInt(getVal(id), 10),
        };
      }
      // checkbox
      return val;
    });

    values.push(genStartingItemsBits());
    values.push(genExcludedChecksBits());
    values.push(genLogicalTricksBits());
    values.push(genPlandoBits());

    return encodeSettings(sSettingsVersion, 's', values);
  }

  const MidnaColorOptions = {
    default: 0,
    preset: 1,
    randomPreset: 2,
    detailed: 3,
  };

  function genMidnaSettings(recolorDefs) {
    const uEnumBitLen = 4;

    function uEnumToBits(number) {
      return numToPaddedBits(number, uEnumBitLen);
    }

    // This implementation will significantly change when recoloring options is
    // fleshed out.
    const selectVal = parseInt(getVal('midnaHairColorFieldset'), 10);

    if (selectVal < 1) {
      return null;
    }

    const version = 0;

    const midnaColorOption = MidnaColorOptions.preset;

    let bits = '1'; // write 1 bit for on
    const versionStr = version.toString(2);
    // write 4 bits for version bitLength
    bits += numToPaddedBits(versionStr.length, 4);
    // write X bits for version
    bits += versionStr;

    bits += uEnumToBits(midnaColorOption);

    if (midnaColorOption === MidnaColorOptions.preset) {
      bits += uEnumToBits(selectVal);
    } else if (midnaColorOption === MidnaColorOptions.detailed) {
      // Will need to add 1 bit for on/off on Active matches Inactive checkbox.
      // Will need to call this once for each, with either rgb or sValue
      // recolorDefs.push(...);
    }

    return {
      type: RawSettingType.bitString,
      bitString: bits,
    };
  }

  function genPSettingsFromUi(returnEvenIfEmpty) {
    // Don't do anything until we sort out pSettings better.
    return '';

    // const values = [].map(({ id, bitLength }) => {
    //   const val = getVal(id);
    //   if (bitLength) {
    //     // select
    //     return {
    //       type: RawSettingType.xBitNum,
    //       bitLength,
    //       value: parseInt(getVal(id), 10),
    //     };
    //   }
    //   // checkbox
    //   return val;
    // });

    // if (
    //   !returnEvenIfEmpty &&
    //   values.every((x) => {
    //     if (x) {
    //       return x.type === RawSettingType.xBitNum && x.value === 0;
    //     }

    //     return true;
    //   })
    // ) {
    //   return '';
    // }

    // return encodeSettings(0, 'p', values);
  }

  function decodeSettingsHeader(settingsString) {
    const match = settingsString.match(/^([a-fA-F0-9])+([sp])(.)/);
    if (match == null) {
      throw new Error('Invalid settings string.');
    }

    const version = parseInt(match[1], 16);
    const type = match[2];
    const lengthBits = sixBitCharsToBitString(match[3]);

    // return match;

    // extra bits, then lengthLength
    const extraBits = parseInt(lengthBits.substring(0, 3), 2);
    const lengthLength = parseInt(lengthBits.substring(3), 2);
    if (lengthLength < 1) {
      throw new Error('Invalid settings string.');
    }

    const lengthCharsStart = match[0].length;
    const contentStart = lengthCharsStart + lengthLength;

    if (contentStart > settingsString.length) {
      throw new Error('Invalid settings string.');
    }
    const contentLengthEncoded = settingsString.substring(
      lengthCharsStart,
      contentStart
    );
    const contentNumChars = parseInt(
      sixBitCharsToBitString(contentLengthEncoded),
      2
    );

    if (contentStart + contentNumChars > settingsString.length) {
      throw new Error('Invalid settings string.');
    }
    const chars = settingsString.substring(
      contentStart,
      contentStart + contentNumChars
    );
    let bits = sixBitCharsToBitString(chars);

    if (extraBits > 0) {
      if (bits.length < 1) {
        throw new Error('Invalid settings string.');
      }
      bits = bits.substring(0, bits.length - (6 - extraBits));
    }

    const remaining = settingsString.substring(contentStart + contentNumChars);

    return {
      version,
      type,
      bits,
      remaining,
    };
  }

  function breakUpSettingsString(settingsString) {
    // TODO: handle null check
    let remainingSettingsString = settingsString;

    const settingsByType = {};

    while (remainingSettingsString) {
      const obj = decodeSettingsHeader(remainingSettingsString);
      if (settingsByType[obj.type]) {
        return { error: `Multiple settings in string of type '${obj.type}'.` };
      }

      remainingSettingsString = obj.remaining;
      obj.remaining = undefined;
      settingsByType[obj.type] = obj;
    }

    return settingsByType;
  }

  function BitsProcessor(bits) {
    let remaining = bits;

    function nextXBitsAsNum(numBits) {
      if (remaining.length < numBits) {
        throw new Error(
          `Asked for ${numBits} bits, but only had ${remaining.length} remaining.`
        );
      }

      const value = parseInt(remaining.substring(0, numBits), 2);
      remaining = remaining.substring(numBits);
      return value;
    }

    function nextBoolean() {
      return Boolean(nextXBitsAsNum(1));
    }

    function nextEolList(bitLength) {
      const eolValue = genEolValue(bitLength);

      const list = [];

      while (true) {
        if (remaining.length < bitLength) {
          throw new Error('Not enough bits remaining.');
        }

        const val = nextXBitsAsNum(bitLength);

        if (val === eolValue) {
          break;
        } else {
          list.push(val);
        }
      }

      return list;
    }

    function genEolValue(bitLength) {
      let eolValue = 0;
      for (let i = 0; i < bitLength; i++) {
        eolValue += 1 << i;
      }
      return eolValue;
    }

    function nextPlandoList(version) {
      const list = [];

      const numCheckIdBits = version >= 6 ? 10 : 9;
      const numItemIdBits = version >= 7 ? 9 : 8;
      const eolValue = genEolValue(numCheckIdBits);

      while (true) {
        if (remaining.length < numCheckIdBits) {
          throw new Error('Not enough bits remaining.');
        }

        const checkId = nextXBitsAsNum(numCheckIdBits);
        if (checkId === eolValue) {
          break;
        } else {
          const itemId = nextXBitsAsNum(numItemIdBits);
          list.push([checkId, itemId]);
        }
      }

      return list;
    }

    function getVlq16BitLength(num) {
      if (num < 2) {
        return 5;
      }

      let bitsNeeded = 1;
      for (let i = 2; i <= 16; i++) {
        const oneOverMax = 1 << i;
        if (num < oneOverMax) {
          bitsNeeded = i - 1;
          break;
        }
      }

      return 4 + bitsNeeded;
    }

    function nextVlq16() {
      if (remaining.Length < 4) {
        throw new Error('Not enough bits remaining');
      }

      const val = decodeVlq16(remaining);
      remaining = remaining.substring(getVlq16BitLength(val));

      return val;
    }

    function nextRecolorTableEntry() {
      const type = nextXBitsAsNum(3);
      let value;

      if (type === RecolorDefType.twentyFourBitRgb) {
        value = nextXBitsAsNum(24);
      } else {
        throw new Error(
          'Not currently supporting anything other than 24-bit colors.'
        );
      }

      return { type, value };
    }

    function nextRecolorDefs() {
      const result = {};

      if (!nextBoolean()) {
        return result;
      }

      const version = nextVlq16();
      const smallestRecolorId = nextVlq16();
      const largestRecolorId = nextVlq16();

      const onRecolorIds = [];

      for (let i = smallestRecolorId; i <= largestRecolorId; i++) {
        if (nextBoolean()) {
          onRecolorIds.push(i);
        }
      }

      for (let i = 0; i < onRecolorIds.length; i++) {
        const recolorId = onRecolorIds[i];

        // Read next recolor table entry
        const obj = nextRecolorTableEntry();
        result[recolorId] = obj;
      }

      return result;
    }

    return {
      nextXBitsAsNum,
      nextBoolean,
      nextEolList,
      nextPlandoList,
      nextRecolorDefs,
    };
  }

  function decodeSSettings({ version, bits }) {
    const processor = BitsProcessor(bits);
    const res = {};

    function processBasic({ id, bitLength }) {
      if (bitLength != null) {
        const num = processor.nextXBitsAsNum(bitLength);
        res[id] = num;
      } else {
        const num = processor.nextBoolean();
        res[id] = num;
      }
    }

    processBasic({ id: 'logicRules', bitLength: 2 });
    processBasic({ id: 'castleRequirements', bitLength: 3 });
    processBasic({ id: 'palaceRequirements', bitLength: 2 });
    processBasic({ id: 'faronWoodsLogic', bitLength: 1 });
    processBasic({ id: 'goldenBugs' });
    processBasic({ id: 'skyCharacters' });
    processBasic({ id: 'giftsFromNpcs' });
    if (version >= 4) {
      // `poes` changed from a checkbox to a select
      processBasic({ id: 'poes', bitLength: 2 });
    } else {
      const poeSettings = {
        vanilla: 0,
        overworld: 1,
        dungeons: 2,
        all: 3,
      };
      const shufflePoes = processor.nextBoolean();
      res.poes = shufflePoes ? poeSettings.all : poeSettings.vanilla;
    }
    processBasic({ id: 'shopItems' });
    processBasic({ id: 'hiddenSkills' });
    if (version >= 7) {
      // dungeon items were broken out into their individual dungeon keys setting
      processBasic({ id: 'ftSmallKeys', bitLength: 3 });
      processBasic({ id: 'gmSmallKeys', bitLength: 3 });
      processBasic({ id: 'lbtSmallKeys', bitLength: 3 });
      processBasic({ id: 'agSmallKeys', bitLength: 3 });
      processBasic({ id: 'sprSmallKeys', bitLength: 3 });
      processBasic({ id: 'totSmallKeys', bitLength: 3 });
      processBasic({ id: 'citsSmallKeys', bitLength: 3 });
      processBasic({ id: 'potSmallKeys', bitLength: 3 });
      processBasic({ id: 'hcSmallKeys', bitLength: 3 });
      processBasic({ id: 'ftBigKey', bitLength: 3 });
      processBasic({ id: 'gmBigKeys', bitLength: 3 });
      processBasic({ id: 'lbtBigKey', bitLength: 3 });
      processBasic({ id: 'agBigKey', bitLength: 3 });
      processBasic({ id: 'sprBigKey', bitLength: 3 });
      processBasic({ id: 'totBigKey', bitLength: 3 });
      processBasic({ id: 'citsBigKey', bitLength: 3 });
      processBasic({ id: 'potBigKey', bitLength: 3 });
      processBasic({ id: 'hcBigKey', bitLength: 3 });
      processBasic({ id: 'ftMapAndCompass', bitLength: 3 });
      processBasic({ id: 'gmMapAndCompass', bitLength: 3 });
      processBasic({ id: 'lbtMapAndCompass', bitLength: 3 });
      processBasic({ id: 'agMapAndCompass', bitLength: 3 });
      processBasic({ id: 'sprMapAndCompass', bitLength: 3 });
      processBasic({ id: 'totMapAndCompass', bitLength: 3 });
      processBasic({ id: 'citsMapAndCompass', bitLength: 3 });
      processBasic({ id: 'potMapAndCompass', bitLength: 3 });
      processBasic({ id: 'hcMapAndCompass', bitLength: 3 });
    } else {
      const smallKeyValue = processor.nextXBitsAsNum(3);
      const bigKeyValue = processor.nextXBitsAsNum(3);
      const mapCompassValue = processor.nextXBitsAsNum(3);
      res.ftSmallKeys = smallKeyValue;
      res.gmSmallKeys = smallKeyValue;
      res.lbtSmallKeys = smallKeyValue;
      res.agSmallKeys = smallKeyValue;
      res.sprSmallKeys = smallKeyValue;
      res.totSmallKeys = smallKeyValue;
      res.citsSmallKeys = smallKeyValue;
      res.potSmallKeys = smallKeyValue;
      res.hcSmallKeys = smallKeyValue;

      res.ftBigKey = bigKeyValue;
      res.gmBigKeys = bigKeyValue;
      res.lbtBigKey = bigKeyValue;
      res.agBigKey = bigKeyValue;
      res.sprBigKey = bigKeyValue;
      res.totBigKey = bigKeyValue;
      res.citsBigKey = bigKeyValue;
      res.potBigKey = bigKeyValue;
      res.hcBigKey = bigKeyValue;

      res.ftMapAndCompass = mapCompassValue;
      res.gmMapAndCompass = mapCompassValue;
      res.lbtMapAndCompass = mapCompassValue;
      res.agMapAndCompass = mapCompassValue;
      res.sprMapAndCompass = mapCompassValue;
      res.totMapAndCompass = mapCompassValue;
      res.citsMapAndCompass = mapCompassValue;
      res.potMapAndCompass = mapCompassValue;
      res.hcMapAndCompass = mapCompassValue;
    }

    processBasic({ id: 'skipIntro' });
    processBasic({ id: 'faronTwilightCleared' });
    processBasic({ id: 'eldinTwilightCleared' });
    processBasic({ id: 'lanayruTwilightCleared' });
    processBasic({ id: 'skipMdh' });
    processBasic({ id: 'skipMinorCutscenes' });
    processBasic({ id: 'fastIronBoots' });
    processBasic({ id: 'quickTransform' });
    processBasic({ id: 'transformAnywhere' });
    if (version >= 6) {
      // `increaseWalletCapacity` changed from a checkbox to a select
      processBasic({ id: 'walletSize', bitLength: 2 });
    } else {
      const walletSize = {
        minimal: 0,
        vanilla: 1,
        hd: 2,
        large: 3,
      };
      const walletSizeValue = processor.nextBoolean();
      if (walletSizeValue) {
        res.walletSize = walletSize.large;
      } else {
        res.walletSize = walletSize.vanilla;
      }
    }
    processBasic({ id: 'shopModelsShowTheReplacedItem' });
    processBasic({ id: 'trapItemsFrequency', bitLength: 3 });
    processBasic({ id: 'barrenDungeons' });
    if (version >= 2) {
      // `goronMinesEntrance` changed from a checkbox to a select
      processBasic({ id: 'goronMinesEntrance', bitLength: 2 });
    } else {
      const goronMinesEntrance = {
        closed: 0,
        noWrestling: 1,
        open: 2,
      };
      const skipMinesEntrance = processor.nextBoolean();
      res.goronMinesEntrance = skipMinesEntrance
        ? goronMinesEntrance.noWrestling
        : goronMinesEntrance.closed;
    }
    processBasic({ id: 'skipLakebedEntrance' });
    processBasic({ id: 'skipArbitersEntrance' });
    processBasic({ id: 'skipSnowpeakEntrance' });
    if (version >= 6) {
      // `totEntrance` changed uses and meaning and was split into two different settings
      processBasic({ id: 'skipGroveEntrance' });
      processBasic({ id: 'totEntrance', bitLength: 3 });
    } else {
      const totEntrance = {
        closed: 0,
        openGrove: 1,
        open: 2,
      };
      const swordReq = {
        none: 0,
        masterSword: 3,
      };

      if (version >= 1) {
        // `totEntrance` changed from a checkbox to a select
        processBasic({ id: 'totEntrance', bitLength: 2 });
        if (res.totEntrance === totEntrance.open) {
          res.skipGroveEntrance = true;
          res.totEntrance = swordReq.none;
        } else if (res.totEntrance === totEntrance.openGrove) {
          res.skipGroveEntrance = true;
          res.totEntrance = swordReq.masterSword;
        } else {
          // Closed
          res.skipGroveEntrance = false;
          res.totEntrance = swordReq.masterSword;
        }
      } else {
        const totOpen = processor.nextBoolean();
        res.skipGroveEntrance = totOpen;
        res.totEntrance = totOpen ? swordReq.none : swordReq.masterSword;
      }
    }

    processBasic({ id: 'skipCityEntrance' });
    if (version >= 1) {
      // `instantText' added as an option in version 1
      processBasic({ id: 'instantText' });
    }
    if (version >= 3) {
      // `openMap' and 'spinnerSpeed' and 'openDot' were added as options in version 3
      processBasic({ id: 'openMap' });
      processBasic({ id: 'increaseSpinnerSpeed' });
      processBasic({ id: 'openDot' });
    }
    if (version >= 4) {
      processBasic({ id: 'itemScarcity', bitLength: 2 });
      processBasic({ id: 'damageMagnification', bitLength: 3 });
      processBasic({ id: 'bonksDoDamage' });
      // In string version 7, "shuffleRewards" was split into two seperate settings
      if (version >= 7) {
        processBasic({ id: 'shuffleFusedShadows' });
        processBasic({ id: 'shuffleMirrorShards' });
      } else {
        const shuffleRewards = processor.nextBoolean();
        res.shuffleFusedShadows = shuffleRewards;
        res.shuffleMirrorShards = shuffleRewards;
      }
    } else {
      res.itemScarcity = 0; // Vanilla
      res.damageMagnification = 1; // Vanilla
      res.bonksDoDamage = 0; // Vanilla
      res.shuffleFusedShadows = 0; // Vanilla
      res.shuffleMirrorShards = 0; // Vanilla
    }
    if (version >= 5) {
      processBasic({ id: 'skipMajorCutscenes' });
      processBasic({ id: 'noSmallKeysOnBosses' });
      processBasic({ id: 'startingToD', bitLength: 3 });
      processBasic({ id: 'hintDistribution', bitLength: 5 });
    } else {
      res.skipMajorCutscenes = 1; // Vanilla
      res.noSmallKeysOnBosses = false;
      res.startingToD = 1; // Noon, which the previous rando versions used.
      res.hintDistribution = 0; // None
    }
    if (version >= 6) {
      processBasic({ id: 'randomizeStartingPoint' });
      processBasic({ id: 'hiddenRupees' });
      processBasic({ id: 'gmShortcut' });
      processBasic({ id: 'hcShortcut' });
      processBasic({ id: 'iliaQuest', bitLength: 3 });
      processBasic({ id: 'mirrorChamber', bitLength: 2 });
      processBasic({ id: 'dungeonER', bitLength: 2 });
      processBasic({ id: 'unpairEntrances' });
      processBasic({ id: 'decoupleEntrances' });
      processBasic({ id: 'freestandingRupees' });
      processBasic({ id: 'castleRequirementCount', bitLength: 6 });
      processBasic({ id: 'castleBKRequirements', bitLength: 3 });
      processBasic({ id: 'castleBKRequirementCount', bitLength: 6 });
      processBasic({ id: 'autoFillWallet' });
      processBasic({ id: 'skipBridgeDonation' });
      processBasic({ id: 'maloShopDonation', bitLength: 11 });
      processBasic({ id: 'hintImportance', bitLength: 2 });
      processBasic({ id: 'noPlandoHints' });
      processBasic({ id: 'adjustHintsForCompletionists' });
      processBasic({ id: 'hintDungeonEntrances' });
    } else {
      res.randomizeStartingPoint = false; // Vanilla
      res.hiddenRupees = false; // Vanilla
      res.gmShortcut = false;
      res.hcShortcut = false;
      res.iliaQuest = 0; // Vanilla
      res.mirrorChamber = 0; // Vanilla
      res.dungeonER = 0; // Vanilla
      res.unpairEntrances = false; // Vanilla
      res.decoupleEntrances = false; // Vanilla
      res.freestandingRupees = false; // Vanilla
      switch (res.castleRequirements) {
        case 1: {
          res.castleRequirementCount = 3;
          break;
        }
        case 2: {
          res.castleRequirementCount = 4;
          break;
        }
        case 3: {
          res.castleRequirementCount = 8;
          break;
        }
        default: {
          res.castleRequirementCount = 1;
          break;
        }
      }
      res.castleBKRequirements = 0;
      res.castleBKRequirementCount = 1;
      res.autoFillWallet = false;
      res.skipBridgeDonation = false;
      res.maloShopDonation = 2000;
      res.hintImportance = 0;
      res.noPlandoHints = false;
      res.adjustHintsForCompletionists = false;
      res.hintDungeonEntrances = false;
    }

    if (version >= 7) {
      processBasic({ id: 'fishJournals' });
      processBasic({ id: 'legendaryLoach' });
      processBasic({ id: 'chestSize' });
      processBasic({ id: 'grottoER' });
      processBasic({ id: 'caveER' });
      processBasic({ id: 'oneWayER' });
      processBasic({ id: 'interiorER' });
      processBasic({ id: 'exteriorER' });
      processBasic({ id: 'bossER' });
      processBasic({ id: 'animalConversations' });
      processBasic({ id: 'spawnGWolves' });
      processBasic({ id: 'shuffleMinigames' });
      processBasic({ id: 'affordableDonations' });
      processBasic({ id: 'ftShortcut' });
      processBasic({ id: 'lbtShortcut' });
      processBasic({ id: 'agShortcut' });
      processBasic({ id: 'sprShortcut' });
      processBasic({ id: 'citsShortcut' });
      processBasic({ id: 'citsFanShortcut' });
      processBasic({ id: 'potShortcut' });
      processBasic({ id: 'alwaysGreatSpin' });
    } else {
      res.fishJournals = false;
      res.legendaryLoach = false;
      res.chestSize = false;
      res.grottoER = false;
      res.caveER = false;
      res.oneWayER = false;
      res.interiorER = false;
      res.exteriorER = false;
      res.bossER = false;
      res.animalConversations = false;
      res.spawnGWolves = false;
      res.shuffleMinigames = false;
      res.affordableDonations = false;
      res.ftShortcut = false;
      res.lbtShortcut = false;
      res.agShortcut = false;
      res.sprShortcut = false;
      res.citsShortcut = false;
      res.citsFanShortcut = false;
      res.potShortcut = false;
      res.alwaysGreatSpin = false;
    }

    res.startingItems = processor.nextEolList(9);

    const numCheckIdBits = version >= 6 ? 10 : 9;
    res.excludedChecks = processor.nextEolList(numCheckIdBits);
    if (version >= 7) {
      res.logicalTricks = processor.nextEolList(10);
    } else {
      res.logicalTricks = [];
    }

    if (version >= 5) {
      res.plando = [];
      const hasPlando = processor.nextBoolean();
      if (hasPlando) {
        res.plando = processor.nextPlandoList(version);
      }
    } else {
      res.plando = [];
    }

    return res;
  }

  // decodePSettings is not currently used until we better sort out pSettings.

  // function decodePSettings({ version, bits }) {
  //   // const processor = BitsProcessor(bits);

  //   // const res = {};

  //   // res.recolorDefs = processor.nextRecolorDefs();

  //   // res.randomizeBgm = processor.nextBoolean();
  //   // res.randomizeFanfares = processor.nextBoolean();
  //   // res.disableEnemyBgm = processor.nextBoolean();

  //   // return res;

  //   const a = [
  //     { id: 'hTunicHatColor', type: 'number', bitLength: 4 },
  //     { id: 'hTunicBodyColor', type: 'number', bitLength: 4 },
  //     { id: 'hTunicSkirtColor', type: 'number', bitLength: 4 },
  //     { id: 'zTunicHatColor', type: 'number', bitLength: 4 },
  //     { id: 'zTunicHelmetColor', type: 'number', bitLength: 4 },
  //     { id: 'zTunicBodyColor', type: 'number', bitLength: 4 },
  //     { id: 'zTunicScalesColor', type: 'number', bitLength: 4 },
  //     { id: 'zTunicBootsColor', type: 'number', bitLength: 4 },
  //     { id: 'lanternColor', type: 'number', bitLength: 4 },
  //     // { id: 'midnaHairColor', type: 'number', bitLength: 1 },
  //     { id: 'heartColor', type: 'number', bitLength: 4 },
  //     { id: 'aBtnColor', type: 'number', bitLength: 4 },
  //     { id: 'bBtnColor', type: 'number', bitLength: 3 },
  //     { id: 'xBtnColor', type: 'number', bitLength: 4 },
  //     { id: 'yBtnColor', type: 'number', bitLength: 4 },
  //     { id: 'zBtnColor', type: 'number', bitLength: 4 },
  //     { id: 'midnaHairBaseColor', type: 'number', bitLength: 4 },
  //     { id: 'midnaHairTipColor', type: 'number', bitLength: 4 },
  //     { id: 'midnaDomeRingColor', type: 'number', bitLength: 4 },

  //     { id: 'randomizeBgm', type: 'number', bitLength: 2 },
  //     { id: 'randomizeFanfares', type: 'boolean' },
  //     { id: 'disableEnemyBgm', type: 'boolean' },
  //   ];

  //   const processor = BitsProcessor(bits);

  //   const res = {};

  //   a.forEach(({ id, type, bitLength }) => {
  //     if (type === 'number') {
  //       const num = processor.nextXBitsAsNum(bitLength);
  //       res[id] = num;
  //     } else if (type === 'boolean') {
  //       const num = processor.nextBoolean();
  //       res[id] = num;
  //     } else {
  //       throw new Error(`Unknown type ${type} while decoding PSettings.`);
  //     }
  //   });

  //   return res;
  // }

  function decodeSettingsString(settingsString) {
    if (settingsString) {
      settingsString = settingsString.trim();
    }

    const byType = breakUpSettingsString(settingsString);

    const result = {};

    if (byType.s) {
      result.s = decodeSSettings(byType.s);
    }

    // Don't do this until we sort out pSettings better.
    // if (byType.p) {
    //   result.p = decodePSettings(byType.p);
    // }

    return result;
  }

  function populateUiFromPSettings(p) {
    // Don't do anything for now until we sort out pSettings.
    return;

    // if (!p) {
    //   return;
    // }

    // uncheckCheckboxes(['cosmeticsTab', 'audioTab']);

    // $('#hTunicHatColorFieldset').val(p.hTunicHatColor);
    // $('#hTunicBodyColorFieldset').val(p.hTunicBodyColor);
    // $('#hTunicSkirtColorFieldset').val(p.hTunicSkirtColor);
    // $('#zTunicHatColorFieldset').val(p.zTunicHatColor);
    // $('#zTunicHelmetColorFieldset').val(p.zTunicHelmetColor);
    // $('#zTunicBodyColorFieldset').val(p.zTunicBodyColor);
    // $('#zTunicScalesColorFieldset').val(p.zTunicScalesColor);
    // $('#zTunicBootsColorFieldset').val(p.zTunicBootsColor);
    // $('#lanternColorFieldset').val(p.lanternColor);
    // // $('#midnaHairColorFieldset').val(p.midnaHairColor);
    // $('#heartColorFieldset').val(p.heartColor);
    // $('#aButtonColorFieldset').val(p.aBtnColor);
    // $('#bButtonColorFieldset').val(p.bBtnColor);
    // $('#xButtonColorFieldset').val(p.xBtnColor);
    // $('#yButtonColorFieldset').val(p.yBtnColor);
    // $('#zButtonColorFieldset').val(p.zBtnColor);
    // $('#midnaHairBaseColorFieldset').val(p.midnaHairBaseColor);
    // $('#midnaHairTipColorFieldset').val(p.midnaHairTipColor);
    // $('#midnaDomeRingColorFieldset').val(p.midnaDomeRingColor);

    // $('#bgmFieldset').val(p.randomizeBgm);
    // $('#randomizeFanfaresCheckbox').prop('checked', p.randomizeFanfares);
    // $('#disableEnemyBGMCheckbox').prop('checked', p.disableEnemyBgm);
  }

  // window.decodeSettingsString = decodeSettingsString;

  let userJwt;

  window.addEventListener('DOMContentLoaded', () => {
    try {
      const jwt = localStorage.getItem('jwt');
      // 'undefined' check is to ignore localStorage jwt if we accidentally
      // saved a bad value which was possible before these changes. Maybe not
      // strictly necessary, but doesn't hurt.
      if (jwt && jwt !== 'undefined') {
        userJwt = jwt;
        return;
      }
    } catch (e) {
      console.error('Could not read jwt from localStorage.');
      console.error(e);
    }

    const jwtEl = document.getElementById('userJwtInput');
    if (jwtEl) {
      userJwt = jwtEl.value;
    }

    if (userJwt) {
      try {
        localStorage.setItem('jwt', userJwt);
      } catch (e) {
        console.error('Could not set jwt to localStorage.');
        console.error(e);
      }
    }
  });

  async function fetchWrapper(resource, init = {}) {
    // Never attach a browser bearer token to an external URL or follow redirects.
    const target = new URL(resource, window.location.href);
    if (target.origin !== window.location.origin || !target.pathname.startsWith('/api/') ||
        target.username || target.password) {
      throw new Error('Authenticated requests must target this site API.');
    }
    const headers = new Headers(init?.headers);
    if (!headers.has('Accept')) headers.set('Accept', 'application/json');
    if (!headers.has('Content-Type')) headers.set('Content-Type', 'application/json');
    if (!headers.has('Authorization')) headers.set('Authorization', `Bearer ${userJwt}`);
    const newInit = { ...init, headers, mode: 'same-origin', credentials: 'same-origin',
      redirect: 'error', cache: 'no-store' };
    return fetch(target.href, newInit).then((res) => {
      if (res.status === 403 && res.headers.get('X-TPR-Auth-Invalid') === '1') {
        try {
          localStorage.removeItem('jwt');
        } catch (e) {
          console.error(`Failed to remove 'jwt' from localStorage.`);
          console.error(e);
          console.error('Please refresh the page.');
        }
      }

      return res;
    });
  }

  function uncheckCheckboxes(parentIds) {
    parentIds.forEach(function (parentId) {
      const parentEl = document.getElementById(parentId);
      if (parentEl) {
        const inputs = parentEl.getElementsByTagName('input');
        for (let i = 0; i < inputs.length; i++) {
          const input = inputs[i];
          if (input.type.toLowerCase() === 'checkbox') {
            input.checked = false;
          }
        }
      }
    });
  }

  function setSlidersToMin(parentIds) {
    parentIds.forEach(function (parentId) {
      const parentEl = document.getElementById(parentId);
      if (parentEl) {
        const inputs = parentEl.getElementsByTagName('input');
        for (let i = 0; i < inputs.length; i++) {
          const input = inputs[i];
          if (input.type.toLowerCase() === 'range') {
            input.value = input.min;
            input.dispatchEvent(new Event('input', { bubbles: true }));
          }
        }
      }
    });
  }

  function encodeBitStringTo6BitsString(bitString) {
    const remainder = bitString.length % 6;
    if (remainder > 0) {
      const missingChars = 6 - remainder;
      bitString += '0'.repeat(missingChars);
    }

    let charString = '';

    const chars =
      '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_';

    let index = 0;
    while (index < bitString.length) {
      const bits = bitString.substring(index, index + 6);
      const charIndex = parseInt(bits, 2);
      charString += chars[charIndex];

      index += 6;
    }

    return charString;
  }

  function encodeMidnaHairBase({ valueNum, rgbVal, isCustomColor }) {
    if (!isCustomColor) {
      return '0' + numToPaddedBits(valueNum, 4);
    }

    let ret = '1';

    let sixCharHex = rgbVal;
    if (sixCharHex.length > 6) {
      sixCharHex = sixCharHex.substring(sixCharHex.length - 6);
    }

    const colors = window.MidnaHairColors.calcBaseAndGlow(sixCharHex);

    ret += window.tpr.shared.hexStrToBits(
      colors.midnaHairBaseLightWorldInactive
    );
    ret += window.tpr.shared.hexStrToBits(
      colors.midnaHairBaseDarkWorldInactive
    );
    ret += window.tpr.shared.hexStrToBits(colors.midnaHairBaseAnyWorldActive);
    ret += window.tpr.shared.hexStrToBits(colors.midnaHairGlowAnyWorldInactive);
    ret += window.tpr.shared.hexStrToBits(sixCharHex); // midnaHairGlowLightWorldActive
    ret += window.tpr.shared.hexStrToBits(colors.midnaHairGlowDarkWorldActive);

    return ret;
  }

  function encodeMidnaHairTips({ valueNum, rgbVal, isCustomColor }) {
    if (!isCustomColor) {
      return '0' + numToPaddedBits(valueNum, 4);
    }

    let ret = '1';

    let sixCharHex = rgbVal;
    if (sixCharHex.length > 6) {
      sixCharHex = sixCharHex.substring(sixCharHex.length - 6);
    }

    const colors = window.MidnaHairColors.calcTips(sixCharHex);

    ret += window.tpr.shared.hexStrToBits(sixCharHex); // midnaHairTipsLightWorldInactive
    ret += window.tpr.shared.hexStrToBits(
      colors.midnaHairTipsDarkWorldAnyActive
    );
    ret += window.tpr.shared.hexStrToBits(colors.midnaHairTipsLightWorldActive);

    return ret;
  }

  /**
   * Converts a hex string like "fc8a" to a bit string like "10110...".
   *
   * @param {string} hexStr hex string to convert to a bit string
   * @return {string} Bit string
   */
  function hexStrToBits(hexStr) {
    if (!hexStr) {
      return '';
    }

    let result = '';

    for (let i = 0; i < hexStr.length; i++) {
      const character = hexStr.substring(i, i + 1);
      const num = parseInt(character, 16);
      result += numToPaddedBits(num, 4);
    }

    return result;
  }

  function genFcSettingsString(patchOnly, version) {
    function getVal(id) {
      const $el = $('#' + id);
      if ($el.length < 1) {
        return false;
      }
      if ($el.prop('nodeName') === 'INPUT' && $el.attr('type') === 'checkbox') {
        return $el.prop('checked');
      }

      return $el.val();
    }

    let values = [];

    let selectedRegion =
      typeof version === 'string' ? version : window.tpr.shared.selectedRegion;
    if (Region.hasOwnProperty(selectedRegion)) {
      values.push({
        type: RawSettingType.xBitNum,
        bitLength: regionBitLength,
        value: parseInt(Region[selectedRegion], 10),
      });
    } else {
      values.push({
        type: RawSettingType.xBitNum,
        bitLength: regionBitLength,
        value: 0,
      });
    }

    const { selectedLanguage } = window.tpr.shared;
    if (EurLanguageTag.hasOwnProperty(selectedLanguage)) {
      values.push({
        type: RawSettingType.xBitNum,
        bitLength: eurLangTagBitLength,
        value: parseInt(EurLanguageTag[selectedLanguage], 10),
      });
    } else {
      values.push({
        type: RawSettingType.xBitNum,
        bitLength: eurLangTagBitLength,
        value: 0,
      });
    }

    values.push(!!patchOnly);

    values = values.concat(
      [
        // { id: 'gameRegion', bitLength: 3 },
        { id: 'includeSpoilerCheckbox' },

        { id: 'bgmFieldset', bitLength: 2 },
        { id: 'randomizeFanfaresCheckbox' },
        { id: 'randomizeSfxCheckbox' },
        { id: 'disableEnemyBGMCheckbox' },
        { id: 'invertCameraCheckbox' },
        { id: 'lightSwordGlowCheckbox' },
        { id: 'hTunicHatColorFieldset', rgb: true },
        { id: 'hTunicBodyColorFieldset', rgb: true },
        { id: 'hTunicSkirtColorFieldset', rgb: true },
        { id: 'zTunicHatColorFieldset', rgb: true },
        { id: 'zTunicHelmetColorFieldset', rgb: true },
        { id: 'zTunicBodyColorFieldset', rgb: true },
        { id: 'zTunicScalesColorFieldset', rgb: true },
        { id: 'zTunicBootsColorFieldset', rgb: true },
        { id: 'msBladeColorFieldset', rgb: true },
        { id: 'msHandleColorFieldset', rgb: true },
        { id: 'boomerangColorFieldset', rgb: true },
        { id: 'ironsColorFieldset', rgb: true },
        { id: 'spinnerColorFieldset', rgb: true },
        { id: 'woodSwordColorFieldset', rgb: true },
        { id: 'eponaColorFieldset', rgb: true },
        { id: 'wolfColorFieldset', rgb: true },
        { id: 'lanternColorFieldset', rgb: true },
        { id: 'lightSwordColorFieldset', rgb: true },
        // { id: 'midnaHairColorFieldset', bitLength: 1 },
        { id: 'heartColorFieldset', rgb: true, storeIndex: true },
        { id: 'aButtonColorFieldset', rgb: true, storeIndex: true },
        { id: 'bButtonColorFieldset', rgb: true, storeIndex: true },
        { id: 'xButtonColorFieldset', rgb: true, storeIndex: true },
        { id: 'yButtonColorFieldset', rgb: true, storeIndex: true },
        { id: 'zButtonColorFieldset', rgb: true, storeIndex: true },
        { id: 'midnaHairBaseColorFieldset', midnaHairBase: true },
        { id: 'midnaHairTipColorFieldset', midnaHairTips: true },
        { id: 'midnaDomeRingColorFieldset', rgb: true, storeIndex: true },
        { id: 'linkHairColorFieldset', rgb: true },
      ].map(
        ({ id, bitLength, rgb, midnaHairBase, midnaHairTips, storeIndex }) => {
          if (bitLength) {
            // select
            localStorage.setItem(id, getVal(id));
            return {
              type: RawSettingType.xBitNum,
              bitLength,
              value: parseInt(getVal(id), 10),
            };
          } else if (rgb) {
            const selVal = getVal(id);
            const $option = $(`#${id}`).find(`option[value="${selVal}"]`);
            const value = $option[0].getAttribute('data-rgb');
            const isCustomColor =
              $option[0].getAttribute('data-custom-color') === 'true';
            if (!isCustomColor) {
              localStorage.setItem(id, '00' + encodeToHexByte(getVal(id)));
            } else {
              localStorage.setItem(id, value);
            }
            return {
              type: RawSettingType.rgb,
              value,
            };
          } else if (midnaHairBase || midnaHairTips) {
            const selVal = getVal(id);
            const $option = $(`#${id}`).find(`option[value="${selVal}"]`);
            const rgbVal = $option[0].getAttribute('data-rgb');
            const isCustomColor =
              $option[0].getAttribute('data-custom-color') === 'true';
            if (isCustomColor) {
              localStorage.setItem(id, rgbVal);
            } else {
              localStorage.setItem(id, '00' + encodeToHexByte(selVal));
            }
            return {
              type: midnaHairTips
                ? RawSettingType.midnaHairTips
                : RawSettingType.midnaHairBase,
              valueNum: parseInt(selVal, 10),
              rgbVal,
              isCustomColor,
            };
          }
          // checkbox
          localStorage.setItem(id, getVal(id));
          return getVal(id);
        }
      )
    );

    let bitString = '';

    // valuesArr.forEach((value) => {
    //   if (typeof value === 'boolean') {
    //     bitString += value ? '1' : '0';
    //   } else if (typeof value === 'string') {
    //     let asNum = parseInt(value, 10);
    //     if (Number.isNaN(asNum)) {
    //       asNum = 0;
    //     }
    //     bitString += toPaddedBits(asNum, 4);
    //   } else if (value && typeof value === 'object') {
    //     if (value.type === RawSettingType.bitString) {
    //       bitString += value.bitString;
    //     }
    //   }
    // });

    values.forEach((value) => {
      if (typeof value === 'boolean') {
        bitString += value ? '1' : '0';
      } else if (typeof value === 'string') {
        let asNum = parseInt(value, 10);
        if (Number.isNaN(asNum)) {
          asNum = 0;
        }
        bitString += numToPaddedBits(asNum, 4);
      } else if (typeof value === 'object') {
        if (value === null) {
          // triple-equals here is intentional for now
          bitString += '0';
        } else {
          switch (value.type) {
            case RawSettingType.bitString:
              bitString += value.bitString;
              break;
            case RawSettingType.xBitNum:
              bitString += numToPaddedBits(value.value, value.bitLength);
              break;
            case RawSettingType.rgb: {
              if (value.value == null) {
                bitString += '0';
              } else {
                bitString += '1';
                bitString += hexStrToBits(value.value);
              }
              break;
            }
            case RawSettingType.midnaHairBase:
              bitString += encodeMidnaHairBase(value);
              break;
            case RawSettingType.midnaHairTips:
              bitString += encodeMidnaHairTips(value);
              break;
          }
        }
      }
    });

    return encodeBitStringTo6BitsString(bitString);
  }

  // Phase 12F.2: legacy file download client removed.

  window.tpr = window.tpr || {};
  window.tpr.shared = {
    Region,
    EurLanguageTag,
    selectedRegion: null,
    genSSettingsFromUi,
    genPSettingsFromUi,
    decodeSettingsString,
    populateUiFromPSettings,
    fetch: fetchWrapper,
    uncheckCheckboxes,
    setSlidersToMin,
    hexStrToBits,
    genFcSettingsString,
  };
})();

function encodeToHexByte(value) {
  const clamped = Math.max(0, Math.min(255, Math.round(value)));
  return clamped.toString(16).padStart(2, '0');
}
