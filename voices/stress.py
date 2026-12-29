import gzip, json, struct, sys

VOWELS = "аеёиоуыэюя"
source, target = sys.argv[1:]


def read(name):
    with gzip.open(f"{source}/{name}.json.gz", "rt", encoding="utf8") as file:
        return json.load(file)


def key(word):
    value = 0xCBF29CE484222325
    for letter in word:
        value = ((value ^ ord(letter)) * 0x100000001B3) & 0xFFFFFFFFFFFFFFFF
    return value >> 29


accents, several, yo, unsure = read("accents"), read("omographs"), read("yo_words"), read("yo_homographs")
rows = {}


def add(word, vowel, dotted):
    if vowel < 16 and word and all("а" <= letter <= "я" or letter == "ё" for letter in word):
        rows[key(word)] = key(word) << 5 | dotted << 4 | vowel


for word, marked in accents.items():
    word = word.lower()
    if word in several or word in unsure or "ё" in word or marked.count("+") != 1:
        continue
    if sum(letter in VOWELS for letter in word) < 2:
        continue
    add(word, sum(letter in VOWELS for letter in marked[: marked.index("+")].lower()), 0)
for word, dotted in yo.items():
    word, dotted = word.lower(), dotted.lower()
    if word not in unsure and word not in several and dotted.count("ё") == 1 and len(word) == len(dotted):
        add(word, sum(letter in VOWELS for letter in dotted[: dotted.index("ё")]), 1)
with open(target, "wb") as file:
    for row in sorted(rows.values()):
        file.write(struct.pack(">Q", row)[3:])
print(len(rows))
