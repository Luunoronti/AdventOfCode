//! AoC 2026 day 2, native version. No harness and no attributes: read the input, print both answers.
//!
//!   cargo run --release              answers for ..\live.txt
//!   cargo run --release -- <file>    answers for another input
//!   cargo run --release -- --bench   timings, to compare with the C# version
//!   cargo test --release             checks the fast versions against the plain ones

use std::arch::x86_64::*;
use std::fs::File;
use std::hint::black_box;
use std::io::{Read, Write};
use std::time::Instant;

/// live.txt of this day, next to the C# solver
const LIVE: &str = concat!(env!("CARGO_MANIFEST_DIR"), r"\..\live.txt");

// ---------------------------------------------------------------------------
// input
// ---------------------------------------------------------------------------

/// bytes that are not colors, kept after the data so the vector code can read whole blocks
const PAD: usize = 64;
const CAPACITY: usize = 16 * 1024;

/// The input on the stack, laid out for the vector code:
/// `buf[0]` is `b'r'` (the start position, color 0), the file follows, the rest stays zero.
struct Input {
    buf: [u8; CAPACITY],
    len: usize,
}

impl Input {
    #[cfg(test)]
    fn from_bytes(data: &[u8]) -> Input {
        assert!(data.len() <= CAPACITY - 1 - PAD, "input too large");
        let mut input = Input { buf: [0; CAPACITY], len: data.len() };
        input.buf[0] = b'r';
        input.buf[1..1 + data.len()].copy_from_slice(data);
        input
    }

    /// One open, the file goes straight into the stack buffer, no heap.
    fn read(path: &str) -> Input {
        let mut file = File::open(path).unwrap_or_else(|e| panic!("cannot open {path}: {e}"));
        let mut input = Input { buf: [0; CAPACITY], len: 0 };
        input.buf[0] = b'r';

        let room = CAPACITY - 1 - PAD;
        loop {
            let free = &mut input.buf[1 + input.len..1 + room];
            let wanted = free.len();
            assert!(wanted > 0, "input too large");
            let got = file.read(free).unwrap_or_else(|e| panic!("cannot read {path}: {e}"));
            input.len += got;
            // a short read from a disk file means the end, so no second call is needed to find it
            if got < wanted {
                break;
            }
        }
        input
    }

    /// the file content
    fn data(&self) -> &[u8] {
        &self.buf[1..1 + self.len]
    }

    fn part1(&self) -> u64 {
        if is_x86_feature_detected!("avx2") {
            // SAFETY: avx2 is there, and the buffer has the leading 'r' and PAD zero bytes after the data
            unsafe { part1_avx2(&self.buf) }
        } else {
            part1_plain(self.data())
        }
    }

    fn part2(&self) -> u64 {
        if is_x86_feature_detected!("avx2") && is_x86_feature_detected!("popcnt") {
            // SAFETY: as above
            part2_from_counts(unsafe { count_colors_avx2(&self.buf) })
        } else {
            part2_plain(self.data())
        }
    }
}

// ---------------------------------------------------------------------------
// plain versions: the same algorithm as Solver.cs, line for line
// ---------------------------------------------------------------------------

#[inline(always)]
fn color_index(c: u8) -> i32 {
    match c {
        b'r' => 0,
        b'o' => 1,
        b'y' => 2,
        b'g' => 3,
        b'b' => 4,
        b'v' => 5,
        _ => -1,
    }
}

#[inline(never)]
fn part1_plain(data: &[u8]) -> u64 {
    let mut curr = 0;
    let mut sum = 0u64;

    for &c in data {
        // get color's distance from 0
        let target = color_index(c);
        if target < 0 {
            break;
        }

        // distance from current to specified color
        let dist = (target - curr + 5) % 6 + 1;

        sum += dist as u64;
        curr = target;
    }

    sum
}

#[inline(never)]
fn part2_plain(data: &[u8]) -> u64 {
    // we do not care about program order anymore,
    // we care how much instructions of each color we have
    // and how much we have in total
    let mut colors = [0u32; 6];
    let mut total = 0u32;
    for &c in data {
        let index = color_index(c);
        if index < 0 {
            break;
        }
        colors[index as usize] += 1;
        total += 1;
    }

    let mut curr = 0usize;
    let mut sum = 0u64;

    while total > 0 {
        // look for the longest possible move
        for dist in (1..=6).rev() {
            let target = (curr + dist) % 6;

            // if no colors of this distance are left, try one less
            if colors[target] == 0 {
                continue;
            }

            // we have the color, use it and advance
            colors[target] -= 1;
            total -= 1;
            sum += dist as u64;
            curr = target;

            // go back, look for next best move
            break;
        }
    }

    sum
}

// ---------------------------------------------------------------------------
// fast versions
// ---------------------------------------------------------------------------

/// 32 bytes to keep, then 32 to drop: read at offset 32 - k to keep only the first k bytes of a block
static KEEP_FIRST: [u8; 64] = {
    let mut mask = [0u8; 64];
    let mut i = 0;
    while i < 32 {
        mask[i] = 0xFF;
        i += 1;
    }
    mask
};

/// Part 1, 32 instructions at a time.
///
/// The cost of an instruction depends only on its color and the color before it,
/// so all of them can be computed independently and summed.
/// `(c >> 1) & 15` is different for each of the six letters: b=1 g=3 o=7 r=9 v=11 y=12.
///
/// `padded` must start with `b'r'` and have at least `PAD` non-color bytes after the data.
#[target_feature(enable = "avx2")]
#[inline(never)]
fn part1_avx2(padded: &[u8]) -> u64 {
    #[rustfmt::skip]
    let color_of_slot = _mm256_broadcastsi128_si256(_mm_setr_epi8(
        //  0  b  2  g  4  5  6  o  8  r 10  v  y 13 14 15
            0, 4, 0, 3, 0, 0, 0, 1, 0, 0, 0, 5, 2, 0, 0, 0));
    // the letter each slot stands for; the other slots hold a byte that can never land in them,
    // so comparing with the input tells colors from everything else (newline, the zero padding)
    #[rustfmt::skip]
    let letter_of_slot = _mm256_broadcastsi128_si256(_mm_setr_epi8(
        -1, b'b' as i8, -1, b'g' as i8, -1, -1, -1, b'o' as i8,
        -1, b'r' as i8, -1, b'v' as i8, b'y' as i8, -1, -1, 0));
    // (target - curr + 5) is 0..=10, the cost is that modulo 6, plus 1
    #[rustfmt::skip]
    let cost = _mm256_broadcastsi128_si256(_mm_setr_epi8(
        1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 0, 0, 0, 0, 0));
    let low_nibble = _mm256_set1_epi8(0x0F);
    let five = _mm256_set1_epi8(5);
    let zero = _mm256_setzero_si256();

    let mut sums = zero;
    let mut i = 0usize;
    loop {
        debug_assert!(i + 33 <= padded.len());
        // SAFETY: a block is only reached when everything before it was colors, and PAD bytes
        // follow the last color, so both loads stay inside the buffer
        let (before, current) = unsafe {
            (
                _mm256_loadu_si256(padded.as_ptr().add(i).cast()),
                _mm256_loadu_si256(padded.as_ptr().add(i + 1).cast()),
            )
        };

        let slot_before = _mm256_and_si256(_mm256_srli_epi16(before, 1), low_nibble);
        let slot_current = _mm256_and_si256(_mm256_srli_epi16(current, 1), low_nibble);

        let is_color = _mm256_cmpeq_epi8(_mm256_shuffle_epi8(letter_of_slot, slot_current), current);
        let colors = _mm256_movemask_epi8(is_color) as u32;

        let step = _mm256_add_epi8(
            _mm256_sub_epi8(
                _mm256_shuffle_epi8(color_of_slot, slot_current),
                _mm256_shuffle_epi8(color_of_slot, slot_before),
            ),
            five,
        );
        let mut costs = _mm256_shuffle_epi8(cost, step);

        if colors != u32::MAX {
            // the program ends inside this block: keep only the instructions before the end
            let count = colors.trailing_ones() as usize;
            // SAFETY: count is 0..=31, so the 32 bytes read are inside KEEP_FIRST
            let keep = unsafe { _mm256_loadu_si256(KEEP_FIRST.as_ptr().add(32 - count).cast()) };
            costs = _mm256_and_si256(costs, keep);
            sums = _mm256_add_epi64(sums, _mm256_sad_epu8(costs, zero));
            break;
        }

        sums = _mm256_add_epi64(sums, _mm256_sad_epu8(costs, zero));
        i += 32;
    }

    let halves = _mm_add_epi64(_mm256_castsi256_si128(sums), _mm256_extracti128_si256(sums, 1));
    (_mm_cvtsi128_si64(halves) + _mm_extract_epi64(halves, 1)) as u64
}

/// How many instructions of each color the program has, 32 bytes at a time.
/// Same requirements for `padded` as in `part1_avx2`.
#[target_feature(enable = "avx2,popcnt")]
#[inline(never)]
fn count_colors_avx2(padded: &[u8]) -> [u64; 6] {
    let letters = [
        _mm256_set1_epi8(b'r' as i8),
        _mm256_set1_epi8(b'o' as i8),
        _mm256_set1_epi8(b'y' as i8),
        _mm256_set1_epi8(b'g' as i8),
        _mm256_set1_epi8(b'b' as i8),
        _mm256_set1_epi8(b'v' as i8),
    ];

    let mut counts = [0u64; 6];
    let mut i = 1usize; // the data starts after the leading 'r'
    loop {
        debug_assert!(i + 32 <= padded.len());
        // SAFETY: as in part1_avx2
        let current = unsafe { _mm256_loadu_si256(padded.as_ptr().add(i).cast()) };

        let mut found = [0u32; 6];
        let mut colors = 0u32;
        for color in 0..6 {
            found[color] = _mm256_movemask_epi8(_mm256_cmpeq_epi8(current, letters[color])) as u32;
            colors |= found[color];
        }

        if colors != u32::MAX {
            // the program ends inside this block
            let keep = (1u32 << colors.trailing_ones()) - 1;
            for color in 0..6 {
                counts[color] += (found[color] & keep).count_ones() as u64;
            }
            return counts;
        }

        for color in 0..6 {
            counts[color] += found[color].count_ones() as u64;
        }
        i += 32;
    }
}

/// Part 2 without walking instruction by instruction.
///
/// The longest move is 6, which stays on the same color. So once we arrive on a color,
/// all the other instructions of that color follow at 6 each, and only then do we look
/// for the next color. That is at most six jumps for the whole program.
fn part2_from_counts(mut counts: [u64; 6]) -> u64 {
    let mut curr = 0usize;
    let mut sum = 0u64;

    loop {
        // look for the longest possible move
        let Some(dist) = (1..=6usize).rev().find(|dist| counts[(curr + dist) % 6] > 0) else {
            return sum;
        };
        let target = (curr + dist) % 6;

        sum += dist as u64 + 6 * (counts[target] - 1);
        counts[target] = 0;
        curr = target;
    }
}

// ---------------------------------------------------------------------------
// benchmark
// ---------------------------------------------------------------------------

struct Timing {
    mean: f64,
    stddev: f64,
    median: f64,
    min: f64,
}

/// Nanoseconds for one call of `run`.
/// Calls are timed in batches, because one call is far below the resolution of the clock.
fn measure(mut run: impl FnMut() -> u64) -> Timing {
    const SAMPLES: usize = 30;
    const SAMPLE_NANOS: u128 = 20_000_000;

    // grow the batch until it takes long enough; this is also the warm-up
    let mut batch = 1u64;
    loop {
        let start = Instant::now();
        for _ in 0..batch {
            black_box(run());
        }
        if start.elapsed().as_nanos() >= SAMPLE_NANOS || batch >= 1 << 40 {
            break;
        }
        batch *= 2;
    }

    let mut samples = [0f64; SAMPLES];
    for sample in samples.iter_mut() {
        let start = Instant::now();
        for _ in 0..batch {
            black_box(run());
        }
        *sample = start.elapsed().as_nanos() as f64 / batch as f64;
    }

    samples.sort_by(|a, b| a.total_cmp(b));
    let mean = samples.iter().sum::<f64>() / SAMPLES as f64;
    let variance = samples.iter().map(|s| (s - mean) * (s - mean)).sum::<f64>() / (SAMPLES - 1) as f64;
    Timing {
        mean,
        stddev: variance.sqrt(),
        median: (samples[SAMPLES / 2 - 1] + samples[SAMPLES / 2]) / 2.0,
        min: samples[0],
    }
}

fn benchmark(path: &str) {
    let input = Input::read(path);
    let expected1 = part1_plain(input.data());
    let expected2 = part2_plain(input.data());
    assert_eq!(input.part1(), expected1, "part 1: the fast version disagrees with the plain one");
    assert_eq!(input.part2(), expected2, "part 2: the fast version disagrees with the plain one");

    println!("input: {path} ({} bytes), part 1 = {expected1}, part 2 = {expected2}", input.len);
    println!();
    println!("{:<44} {:>12} {:>10} {:>12} {:>12}", "", "mean", "stddev", "median", "min");

    let report = |name: &str, timing: Timing| {
        println!(
            "{name:<44} {:>9.1} ns {:>7.1} ns {:>9.1} ns {:>9.1} ns",
            timing.mean, timing.stddev, timing.median, timing.min
        );
    };

    // black_box on the input keeps the compiler from computing the answer once, outside the loop
    report("part 1, same algorithm as C#", measure(|| part1_plain(black_box(input.data()))));
    report("part 2, same algorithm as C#", measure(|| part2_plain(black_box(input.data()))));
    report("part 1, vectorized", measure(|| black_box(&input).part1()));
    report("part 2, vectorized + six jumps", measure(|| black_box(&input).part2()));
    report("both parts, vectorized", measure(|| {
        let input = black_box(&input);
        input.part1() + input.part2()
    }));
    report("open + read the file, nothing else", measure(|| Input::read(black_box(path)).len as u64));
    report("whole job: open, read, both parts", measure(|| {
        let input = Input::read(black_box(path));
        input.part1() + input.part2()
    }));
}

// ---------------------------------------------------------------------------

fn main() {
    let argument = std::env::args().nth(1);

    if argument.as_deref() == Some("--bench") {
        let path = std::env::args().nth(2);
        benchmark(path.as_deref().unwrap_or(LIVE));
        return;
    }

    let input = Input::read(argument.as_deref().unwrap_or(LIVE));
    let answer = format!("Part 1: {}\nPart 2: {}\n", input.part1(), input.part2());
    std::io::stdout().write_all(answer.as_bytes()).unwrap();
}

#[cfg(test)]
mod tests {
    use super::*;

    fn check(data: &[u8]) {
        let input = Input::from_bytes(data);
        assert_eq!(input.part1(), part1_plain(data), "part 1 for {:?}", String::from_utf8_lossy(data));
        assert_eq!(input.part2(), part2_plain(data), "part 2 for {:?}", String::from_utf8_lossy(data));
    }

    #[test]
    fn examples() {
        assert_eq!(part1_plain(b"obbvb"), 16);
        assert_eq!(part2_plain(b"rybryb"), 32);
        assert_eq!(part2_plain(b"vrvbvg"), 33);
        assert_eq!(part2_plain(b"groovyyoyo"), 55);
        assert_eq!(part2_plain(b"roygbvroygbvroygbv"), 103);
        for example in [&b"obbvb"[..], b"rybryb", b"vrvbvg", b"groovyyoyo", b"roygbvroygbvroygbv"] {
            check(example);
        }
    }

    #[test]
    fn edges() {
        check(b"");
        check(b"\n");
        check(b"r");
        check(b"v\r\n");
        check(b"roygbv\nroygbv"); // stops at the first byte that is not a color
        check(b"royXgbv");
    }

    /// random programs of every length around the block size, with and without a line ending
    #[test]
    fn random_programs() {
        let mut state = 0x2545_F491_4F6C_DD1Du64;
        let mut next = move || {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            state
        };

        for length in 0..300usize {
            for round in 0..40 {
                // some rounds use only a few colors, so runs of the same color and empty colors happen
                let palette = 1 + (next() % 6) as usize;
                let mut data: Vec<u8> = (0..length)
                    .map(|_| b"roygbv"[(next() % 6) as usize % palette.max(1 + round % 6)])
                    .collect();
                match round % 4 {
                    1 => data.push(b'\n'),
                    2 => data.extend_from_slice(b"\r\n"),
                    3 if length > 0 => {
                        let cut = (next() as usize) % length;
                        data[cut] = b'\n';
                    }
                    _ => {}
                }
                check(&data);
            }
        }
    }
}
