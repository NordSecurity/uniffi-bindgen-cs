/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */

using System;
using uniffi.uniffi_033_types;

namespace UniffiCS.BindingTests;

// Types introduced by uniffi-rs 0.33.0: mutable borrowed `&mut [u8]` arguments and remote traits.
public class TestUniffi033Types
{
    [Fact]
    public void MutBytesAreWrittenInPlace()
    {
        var buf = new byte[4];
        Uniffi033TypesMethods.FillBytes(buf, 7);
        Assert.Equal(new byte[] { 7, 7, 7, 7 }, buf);
    }

    [Fact]
    public void MutBytesReturnAValue()
    {
        var buf = new byte[] { 1, 2, 3 };
        Assert.Equal(3u, Uniffi033TypesMethods.ReverseBytes(buf));
        Assert.Equal(new byte[] { 3, 2, 1 }, buf);
    }

    [Fact]
    public void EmptyMutBytesAreAccepted()
    {
        var buf = Array.Empty<byte>();
        Assert.Equal(0u, Uniffi033TypesMethods.ReverseBytes(buf));
    }

    [Fact]
    public void MutAndSharedBytesInOneCall()
    {
        var dst = new byte[3];
        var src = new byte[] { 9, 8, 7, 6 };
        Assert.Equal(3u, Uniffi033TypesMethods.CopyBytes(dst, src));
        Assert.Equal(new byte[] { 9, 8, 7 }, dst);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, src);
    }

    [Fact]
    public void MutBytesCannotAliasAnotherArgument()
    {
        // Rust would see a `&mut [u8]` and a `&[u8]` over the same memory.
        var buf = new byte[] { 1, 2, 3 };
        var e = Assert.Throws<ArgumentException>(() => Uniffi033TypesMethods.CopyBytes(buf, buf));
        Assert.Equal("dst", e.ParamName);
        Assert.Equal(new byte[] { 1, 2, 3 }, buf);
    }

    [Fact]
    public void EmptyMutBytesMayBeTheSameArray()
    {
        var buf = Array.Empty<byte>();
        Assert.Equal(0u, Uniffi033TypesMethods.CopyBytes(buf, buf));
    }

    [Fact]
    public void MutBytesOnAFallibleCall()
    {
        var buf = new byte[] { 41 };
        Assert.Equal((byte)42, Uniffi033TypesMethods.IncrementFirst(buf));
        Assert.Equal(new byte[] { 42 }, buf);
        Assert.Throws<FillException.Empty>(() => Uniffi033TypesMethods.IncrementFirst(Array.Empty<byte>()));
    }

    [Fact]
    public void MutBytesOnAMethod()
    {
        using var source = new ByteSource();
        var first = new byte[2];
        var second = new byte[3];
        Assert.Equal(2u, source.ReadInto(first));
        Assert.Equal(3u, source.ReadInto(second));
        Assert.Equal(new byte[] { 0, 1 }, first);
        Assert.Equal(new byte[] { 2, 3, 4 }, second);
    }

    [Fact]
    public void NullMutBytesThrowBeforeTheCall()
    {
        Assert.Throws<ArgumentNullException>(() => Uniffi033TypesMethods.FillBytes(null!, 1));
    }

    [Fact]
    public void RemoteTraitIsImplementedInRust()
    {
        using var greeter = Uniffi033TypesMethods.PoliteGreeter();
        Assert.Equal("Good day, Ada", greeter.Greet("Ada"));
        Assert.Equal("Good day, Grace", Uniffi033TypesMethods.GreetWith(greeter, "Grace"));
    }
}
